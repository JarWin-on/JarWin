using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;
using Drawing = System.Drawing;
using JarWin.Atoll.Animation;
using JarWin.Atoll.Core;
using JarWin.Atoll.Services;

namespace JarWin.Atoll.Views;

/// <summary>
/// Atoll-style shell with spring morphing, cursor-reactive geometry and direct manipulation.
/// </summary>
public partial class MainWindow : Window
{
    private readonly SpringAnimator _widthAnimator = new(200) { Stiffness = 340, Damping = 31 };
    private readonly SpringAnimator _heightAnimator = new(36) { Stiffness = 340, Damping = 31 };
    private readonly SpringAnimator _contentOpacityAnimator = new(0) { Stiffness = 300, Damping = 28 };
    private readonly SpringAnimator _scaleXAnimator = new(1) { Stiffness = 420, Damping = 12 };
    private readonly SpringAnimator _scaleYAnimator = new(1) { Stiffness = 420, Damping = 12 };

    // Original Atoll reach model: a fast lead point and a slower body follow spring.
    private readonly SpringAnimator _leadX = new(0) { Stiffness = 240, Damping = 15 };
    private readonly SpringAnimator _leadY = new(0) { Stiffness = 240, Damping = 15 };
    private readonly SpringAnimator _bodyX = new(0) { Stiffness = 85, Damping = 13 };
    private readonly SpringAnimator _bodyY = new(0) { Stiffness = 85, Damping = 13 };
    private Point _pullPoint;
    private bool _pullPointSet;
    private readonly SpringAnimator _leanX = new(0) { Stiffness = 190, Damping = 16 };
    private readonly SpringAnimator _leanY = new(0) { Stiffness = 190, Damping = 16 };

    private IslandState _state = IslandState.Compact;
    private bool _pressed;
    private bool _dragging;
    private Point _pressPoint;
    private Point _dragOrigin;
    private Vector _dragDelta;
    private const double DragThreshold = 5;
    private const double SwipeThreshold = 54;
    private readonly DispatcherTimer _glassTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
    private bool _backdropFrontIsPrimary;
    private const double FrostBandDip = 28;
    private const double FrostMoveBandDip = 96;
    private double _activeFrostBandDip = FrostBandDip;
    private GlassEffect? _glassLens;

    // Original Atoll-style capture worker: three reusable frame slots, one pending hand-off,
    // newest-frame-wins semantics, and no screen capture work on the WPF dispatcher.
    private sealed record FrostWant(Drawing.Rectangle Rect, Point CapturedAt, int Width, int Height, int Generation, bool Fast, double MarginDip);
    private sealed class FrostFrame
    {
        public byte[] Pixels = [];
        public int Width, Height, Generation;
        public ulong Signature;
        public Drawing.Rectangle Rect;
        public Point CapturedAt;
        public double MarginDip;
    }
    private readonly AutoResetEvent _frostWake = new(false);
    private readonly System.Collections.Concurrent.ConcurrentQueue<FrostFrame> _frostFree = new();
    private FrostFrame? _frostPending;
    private volatile FrostWant? _frostWant;
    private readonly Thread _frostThread;
    private volatile bool _frostStopping;
    private Drawing.Rectangle _backdropCaptureRect;
    private IntPtr _windowHandle;
    private int _gdiCaptureExclusionApplied;
    private readonly WriteableBitmap?[] _backdropBitmaps = new WriteableBitmap?[2];
    private int _backdropFadeId;
    private long _lastBackdropShownAt;
    private readonly TranslateTransform _backdropBlurShift = new();
    private readonly TranslateTransform _backdropLensShift = new();
    private Point _backdropCapturedAt;
    private bool _hasBackdropFrame;
    private bool _backdropCovered;
    private volatile int _glassGeneration;
    private ChromaticEffect? _chromatic;
    private bool _chromaticTried;

    public MainWindow()
    {
        InitializeComponent();
        BackdropBlurHost.RenderTransform = _backdropBlurShift;
        BackdropLensImage.RenderTransform = _backdropLensShift;
        _glassLens = GlassEffect.TryCreate();
        if (_glassLens != null)
        {
            _glassLens.Input = new VisualBrush(BackdropBlurHost) { Stretch = Stretch.Fill };
            BackdropLensImage.Effect = _glassLens;
            BackdropLensImage.Visibility = Visibility.Visible;
        }
        IslandShape.Fill = new LinearGradientBrush(
            Color.FromArgb(0x70, 22, 22, 26),
            Color.FromArgb(0x50, 12, 12, 16),
            new Point(0.5, 0), new Point(0.5, 1));

        _widthAnimator.Updated += value => Island.Width = value;
        _heightAnimator.Updated += value => Island.Height = value;
        _contentOpacityAnimator.Updated += value => ExpandedContent.Opacity = value;
        _scaleXAnimator.Updated += value => IslandScale.ScaleX = value;
        _scaleYAnimator.Updated += value => IslandScale.ScaleY = value;
        _contentOpacityAnimator.Completed += () =>
        {
            if (_state == IslandState.Compact)
            {
                ExpandedContent.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Visible;
            }
        };

        foreach (var spring in new[] { _leadX, _leadY })
            spring.Updated += _ => UpdateIslandShape();
        _bodyX.Updated += value => { IslandBodyShift.X = value; UpdateIslandShape(); };
        _bodyY.Updated += value => { IslandBodyShift.Y = value; UpdateIslandShape(); };
        _leanX.Updated += value => { IslandSkew.AngleX = value; UpdateBackdropPlacement(); };
        _leanY.Updated += value => { IslandSkew.AngleY = value; UpdateBackdropPlacement(); };

        Loaded += (_, _) =>
        {
            _windowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 0;
            UpdateIslandShape();
            _glassTimer.Start();
        };

        PreviewKeyDown += MainWindow_PreviewKeyDown;
        for (int i = 0; i < 3; i++) _frostFree.Enqueue(new FrostFrame());
        _frostThread = new Thread(FrostCaptureLoop)
        {
            IsBackground = true,
            Name = "JarWin Atoll glass loop",
            Priority = ThreadPriority.BelowNormal
        };
        _frostThread.Start();

        _glassTimer.Tick += (_, _) =>
        {
            _glassTimer.Interval = TimeSpan.FromMilliseconds(
                _dragging || _state == IslandState.Expanded ? 50 : 220);
            UpdateBackdropCaptureRequest();
        };
        Closed += (_, _) =>
        {
            _glassTimer.Stop();
            _frostStopping = true;
            _frostWant = null;
            _frostWake.Set();
            bool workerStopped = _frostThread.Join(2000);
            if (!workerStopped)
                System.Diagnostics.Trace.WriteLine("glass: capture worker did not stop within 2 seconds");
            if (workerStopped)
            {
                _frostWake.Dispose();
                CaptureService.Dispose();
                MagCapture.MarkClean();
                MagCapture.Shutdown();
            }
        };
    }

    /// <summary>Original Atoll chromatic split used as a short transition accent.</summary>
    private void PlayChromatic(double pixels = 7)
    {
        if (!_chromaticTried)
        {
            _chromaticTried = true;
            _chromatic = ChromaticEffect.TryCreate();
        }
        if (_chromatic == null || IslandBody.ActualWidth < 10) return;

        double peak = pixels / Math.Max(200, IslandBody.ActualWidth);
        IslandBody.Effect = _chromatic;
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(peak,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(-peak * 0.35,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), new SineEase()));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(230)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        animation.Completed += (_, _) =>
        {
            if (IslandBody.Effect == _chromatic) IslandBody.Effect = null;
        };
        _chromatic.BeginAnimation(ChromaticEffect.AmountProperty, animation);
    }

    private void ExpandButton_Click(object sender, RoutedEventArgs e) => Expand();
    private void CollapseButton_Click(object sender, RoutedEventArgs e) => Collapse();

    private void Expand()
    {
        if (_state == IslandState.Expanded) return;
        _state = IslandState.Expanded;
        PlayChromatic();
        _leadX.AnimateTo(0);
        _leadY.AnimateTo(0);
        _bodyX.AnimateTo(0);
        _bodyY.AnimateTo(0);
        ExpandedContent.Visibility = Visibility.Visible;
        ExpandedContent.IsHitTestVisible = true;
        CompactView.Visibility = Visibility.Collapsed;
        _widthAnimator.AnimateTo(620);
        _heightAnimator.AnimateTo(360);
        _contentOpacityAnimator.AnimateTo(1);
        _scaleXAnimator.SnapTo(1.02);
        _scaleYAnimator.SnapTo(0.985);
        _scaleXAnimator.AnimateTo(1);
        _scaleYAnimator.AnimateTo(1);
    }

    private void Collapse()
    {
        if (_state == IslandState.Compact) return;
        _state = IslandState.Compact;
        PlayChromatic(5);
        _contentOpacityAnimator.AnimateTo(0);
        _scaleXAnimator.SnapTo(0.985);
        _scaleYAnimator.SnapTo(1.015);
        _scaleXAnimator.AnimateTo(1);
        _scaleYAnimator.AnimateTo(1);
        _widthAnimator.AnimateTo(200);
        _heightAnimator.AnimateTo(36);
        ExpandedContent.IsHitTestVisible = false;
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _state == IslandState.Expanded)
        {
            Collapse();
            e.Handled = true;
        }
    }

    private void Island_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _glassGeneration++;
        UpdateIslandShape();
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
            UpdateReach(e.GetPosition(Island));
    }

    private void Root_MouseLeave(object sender, MouseEventArgs e)
    {
        ResetReach();
    }

    private void ResetReach()
    {
        _leadX.AnimateTo(0);
        _leadY.AnimateTo(0);
        _bodyX.AnimateTo(0);
        _bodyY.AnimateTo(0);
        _leanX.AnimateTo(0);
        _leanY.AnimateTo(0);
    }

    /// <summary>
    /// Original Atoll cursor reach: the nearest point of the rounded outline leads,
    /// while the rest of the island follows more slowly through a second spring.
    /// </summary>
    private void UpdateReach(Point pointer)
    {
        if (_dragging || _state != IslandState.Compact)
        {
            ResetReach();
            return;
        }

        double width = Island.ActualWidth;
        double height = Island.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double radius = Math.Min(18, height / 2);
        // Convert the pointer back into the unshifted island coordinate space.
        double x = pointer.X - _bodyX.Value;
        double y = pointer.Y - _bodyY.Value;
        double dx = x < 0 ? x : x > width ? x - width : 0;
        double dy = y > height ? y - height : y < 0 ? y : 0;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        double vx = 0, vy = 0;

        const double range = 170;
        if (distance > 0 && distance < range)
        {
            double k = 1 - distance / range;
            k = k * k * (3 - 2 * k);
            double cx = Math.Clamp(x, radius, Math.Max(radius, width - radius));
            double cy = Math.Clamp(y, radius, Math.Max(radius, height - radius));
            double ox = x - cx, oy = y - cy;
            double length = Math.Sqrt(ox * ox + oy * oy);
            if (length > 0.001)
            {
                Point near = new(cx + ox / length * radius, cy + oy / length * radius);
                _pullPoint = _pullPointSet
                    ? new Point(_pullPoint.X + (near.X - _pullPoint.X) * 0.3,
                                _pullPoint.Y + (near.Y - _pullPoint.Y) * 0.3)
                    : near;
                _pullPointSet = true;
                double gap = Math.Max(0, length - radius);
                double pull = Math.Min(20 * k, gap * 0.8);
                vx = ox / length * pull;
                vy = oy / length * pull;
            }
        }

        _leadX.AnimateTo(vx);
        _leadY.AnimateTo(vy);
        _bodyX.AnimateTo(vx * 0.42);
        _bodyY.AnimateTo(vy * 0.42);
    }

    private void UpdateIslandShape()
    {
        double width = Island.ActualWidth;
        double height = Island.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double radius = Math.Min(18, height / 2);
        bool pulled = _pullPointSet &&
            Math.Abs(_leadX.Value - _bodyX.Value) + Math.Abs(_leadY.Value - _bodyY.Value) > 0.2;

        Geometry geometry = pulled
            ? FlowGeometry(width, height, radius, _pullPoint,
                new Vector(_leadX.Value - _bodyX.Value, _leadY.Value - _bodyY.Value))
            : new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        geometry.Freeze();
        IslandShape.Data = geometry;

        double band = _activeFrostBandDip;
        BackdropBlurHost.Margin = new Thickness(-band);
        BackdropLensImage.Margin = new Thickness(-band);
        var expandedClip = geometry.Clone();
        expandedClip.Transform = new TranslateTransform(band, band);
        BackdropBlurHost.Clip = expandedClip.Clone();
        BackdropLensImage.Clip = expandedClip;
        UpdateBackdropPlacement();
    }

    /// <summary>
    /// Compensate for island movement since the screenshot was taken. The wallpaper remains fixed
    /// behind the moving glass, and stale frames are hidden once their captured margin no longer covers it.
    /// </summary>
    private bool UpdateBackdropPlacement()
    {
        if (!_hasBackdropFrame || !IsLoaded) return false;
        try
        {
            Point current = Island.PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(Island);
            double currentX = current.X + IslandBodyShift.X * dpi.DpiScaleX;
            double currentY = current.Y + IslandBodyShift.Y * dpi.DpiScaleY;
            double dx = (_backdropCapturedAt.X - currentX) / dpi.DpiScaleX;
            double dy = (_backdropCapturedAt.Y - currentY) / dpi.DpiScaleY;
            double currentWidthPx = Island.ActualWidth * dpi.DpiScaleX;
            double currentHeightPx = Island.ActualHeight * dpi.DpiScaleY;
            bool covers = currentX >= _backdropCaptureRect.Left &&
                currentY >= _backdropCaptureRect.Top &&
                currentX + currentWidthPx <= _backdropCaptureRect.Right &&
                currentY + currentHeightPx <= _backdropCaptureRect.Bottom;

            if (!covers)
            {
                if (_backdropCovered)
                {
                    BackdropBlurHost.BeginAnimation(OpacityProperty, null);
                    BackdropLensImage.BeginAnimation(OpacityProperty, null);
                    BackdropBlurHost.Opacity = 0;
                    BackdropLensImage.Opacity = 0;
                    _backdropCovered = false;
                }
                return false;
            }

            _backdropBlurShift.X = _backdropLensShift.X = dx;
            _backdropBlurShift.Y = _backdropLensShift.Y = dy;
            if (!_backdropCovered)
            {
                BackdropBlurHost.BeginAnimation(OpacityProperty, null);
                BackdropLensImage.BeginAnimation(OpacityProperty, null);
                BackdropBlurHost.Opacity = 1;
                if (_glassLens != null) BackdropLensImage.Opacity = 1;
                _backdropCovered = true;
            }
            return true;
        }
        catch
        {
            BackdropBlurHost.BeginAnimation(OpacityProperty, null);
            BackdropLensImage.BeginAnimation(OpacityProperty, null);
            BackdropBlurHost.Opacity = 0;
            BackdropLensImage.Opacity = 0;
            _backdropCovered = false;
            return false;
        }
    }

    /// <summary>Original Atoll bell-shaped outline deformation around the moving lead point.</summary>
    private static Geometry FlowGeometry(double width, double height, double radius, Point lead, Vector pull)
    {
        var points = new List<Point>(220);
        double spread = 22 + height * 0.75;

        void Add(double x, double y)
        {
            double dx = lead.X - x, dy = lead.Y - y;
            double d2 = (dx * dx + dy * dy) / (spread * spread);
            double amount = 1 / (1 + d2 * (1 + 0.6 * d2));
            points.Add(new Point(x + pull.X * amount, y + pull.Y * amount));
        }

        void Arc(double cx, double cy, double fromDegrees, double toDegrees)
        {
            int count = Math.Max(5, (int)(radius * Math.PI / 2 / 3));
            for (int i = 1; i <= count; i++)
            {
                double angle = (fromDegrees + (toDegrees - fromDegrees) * i / count) * Math.PI / 180;
                Add(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle));
            }
        }

        const double step = 4;
        Add(radius, 0);
        Arc(radius, radius, 270, 180);
        for (double y = radius + step; y < height - radius; y += step) Add(0, y);
        Arc(radius, height - radius, 180, 90);
        for (double x = radius + step; x < width - radius; x += step) Add(x, height);
        Arc(width - radius, height - radius, 90, 0);
        for (double y = height - radius - step; y > radius; y -= step) Add(width, y);
        Arc(width - radius, radius, 0, -90);
        for (double x = width - radius - step; x > radius; x -= step) Add(x, 0);

        var result = new StreamGeometry();
        using (var context = result.Open())
        {
            context.BeginFigure(points[0], true, true);
            context.PolyLineTo(points.Skip(1).ToList(), true, true);
        }
        return result;
    }

    /// <summary>
    /// Publish the current capture geometry to the worker. Like Atoll, the worker reads the window's
    /// current screen rectangle on every pass; a generation invalidates frames from obsolete geometry.
    /// </summary>
    private void UpdateBackdropCaptureRequest()
    {
        if (!IsLoaded || !IsVisible || !Island.IsVisible || Island.ActualWidth <= 0 || Island.ActualHeight <= 0)
        {
            SetBackdropCapturePaused();
            return;
        }

        try
        {
            Point top = Island.PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(Island);
            double marginDip = _dragging ? FrostMoveBandDip : FrostBandDip;
            int mx = (int)Math.Ceiling(marginDip * dpi.DpiScaleX);
            int my = (int)Math.Ceiling(marginDip * dpi.DpiScaleY);
            double bx = IslandBodyShift.X * dpi.DpiScaleX;
            double by = IslandBodyShift.Y * dpi.DpiScaleY;
            Point capturedAt = new(top.X + bx, top.Y + by);
            var rect = new Drawing.Rectangle(
                (int)Math.Round(capturedAt.X) - mx,
                (int)Math.Round(capturedAt.Y) - my,
                Math.Max(1, (int)Math.Round((Island.ActualWidth + marginDip * 2) * dpi.DpiScaleX)),
                Math.Max(1, (int)Math.Round((Island.ActualHeight + marginDip * 2) * dpi.DpiScaleY)));
            int div = _glassLens != null ? 2 : 4;
            int width = Math.Max(1, rect.Width / div);
            int height = Math.Max(1, rect.Height / div);
            bool fast = _dragging || _state == IslandState.Expanded;
            var next = new FrostWant(rect, capturedAt, width, height, _glassGeneration, fast, marginDip);
            var previous = _frostWant;
            if (previous == next) return;
            _frostWant = next;
            if (previous == null || previous.Generation != next.Generation ||
                previous.Width != next.Width || previous.Height != next.Height || previous.Fast != next.Fast)
                _frostWake.Set();
        }
        catch
        {
            SetBackdropCapturePaused();
        }
    }

    private void SetBackdropCapturePaused()
    {
        if (_frostWant == null) return;
        _frostWant = null;
        _glassGeneration++;
        _frostWake.Set();
    }

    private void FrostCaptureLoop()
    {
        int unchanged = 0;
        ulong lastSignature = 0;
        Drawing.Rectangle lastRect = Drawing.Rectangle.Empty;
        FrostWant? lastWant = null;

        while (!_frostStopping)
        {
            FrostWant? want = _frostWant;
            if (want == null)
            {
                _frostWake.WaitOne();
                continue;
            }

            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!_frostFree.TryDequeue(out FrostFrame? frame))
            {
                _frostWake.WaitOne(10);
                continue;
            }

            bool handedOff = false;
            bool magnificationUsed = false;
            try
            {
                if (_frostStopping || _frostWant is not { } current || current.Generation != want.Generation)
                    continue;

                if (frame.Pixels.Length != want.Width * want.Height * 4)
                    frame.Pixels = new byte[checked(want.Width * want.Height * 4)];

                byte[]? pixels = null;
                Task<byte[]?> magnifier = MagCapture.CaptureAsync(
                    _windowHandle,
                    want.Rect, want.Width, want.Height, frame.Pixels);

                if (magnifier.Wait(1000))
                {
                    try
                    {
                        pixels = magnifier.GetAwaiter().GetResult();
                        magnificationUsed = pixels != null;
                    }
                    catch (Exception e) { System.Diagnostics.Trace.WriteLine("glass magnifier: " + e.GetBaseException().Message); }
                }
                else
                {
                    // A timed-out Magnification callback still owns its buffer. Do not recycle this slot
                    // until that callback has finished writing into it.
                    _ = magnifier.ContinueWith(_ => _frostFree.Enqueue(frame),
                        TaskScheduler.Default);
                    handedOff = true;
                    pixels = null;
                }

                if (pixels == null && !handedOff)
                {
                    // If Magnification is unavailable, Atoll's GDI path relies on the island being
                    // excluded from desktop capture. Apply that only for this fallback case.
                    if (MagCapture.Works == false && _windowHandle != IntPtr.Zero &&
                        Interlocked.Exchange(ref _gdiCaptureExclusionApplied, 1) == 0 &&
                        !MagNative.SetWindowDisplayAffinity(_windowHandle, MagNative.WDA_EXCLUDEFROMCAPTURE))
                        System.Diagnostics.Trace.WriteLine("glass: WDA_EXCLUDEFROMCAPTURE is not supported; GDI fallback may include the island");
                    pixels = CaptureService.CaptureSmall(want.Rect, want.Width, want.Height, frame.Pixels);
                }

                if (pixels == null || _frostStopping || _frostWant is not { } latest ||
                    latest.Generation != want.Generation)
                    continue;

                ulong signature = 14695981039346656037UL;
                signature = (signature ^ (uint)want.Width) * 1099511628211UL;
                signature = (signature ^ (uint)want.Height) * 1099511628211UL;
                for (int i = 0; i < pixels.Length; i += 16)
                {
                    signature = (signature ^ pixels[i]) * 1099511628211UL;
                    if (i + 1 < pixels.Length) signature = (signature ^ pixels[i + 1]) * 1099511628211UL;
                    if (i + 2 < pixels.Length) signature = (signature ^ pixels[i + 2]) * 1099511628211UL;
                }

                bool same = signature == lastSignature && want.Rect == lastRect &&
                    lastWant is not null && lastWant.Width == want.Width &&
                    lastWant.Height == want.Height && lastWant.Generation == want.Generation;
                unchanged = same ? unchanged + 1 : 0;
                lastSignature = signature;
                lastRect = want.Rect;
                lastWant = want;
                if (same) continue;

                frame.Pixels = pixels;
                frame.Width = want.Width;
                frame.Height = want.Height;
                frame.Generation = want.Generation;
                frame.Signature = signature;
                frame.Rect = want.Rect;
                frame.CapturedAt = want.CapturedAt;
                frame.MarginDip = want.MarginDip;

                FrostFrame? old = Interlocked.Exchange(ref _frostPending, frame);
                handedOff = true;
                if (old != null)
                    _frostFree.Enqueue(old);
                else
                    Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(ShowBackdropFrame));
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.WriteLine("glass capture worker: " + e.GetBaseException().Message);
            }
            finally
            {
                if (!handedOff) _frostFree.Enqueue(frame);
                int interval = unchanged >= 10 ? 600 : want.Fast ? 50 : 220;
                if (magnificationUsed) interval = Math.Max(interval, 125); // Atoll caps Magnification at 8 grabs/second.
                int spent = (int)((System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000 /
                    System.Diagnostics.Stopwatch.Frequency);
                if (!_frostStopping)
                    _frostWake.WaitOne(Math.Max(1, interval - spent));
            }
        }

        FrostFrame? pending = Interlocked.Exchange(ref _frostPending, null);
        if (pending != null) _frostFree.Enqueue(pending);
    }

    /// <summary>UI-thread frame hand-off. A stale generation is discarded without touching the visible frame.</summary>
    private void ShowBackdropFrame()
    {
        FrostFrame? frame = Interlocked.Exchange(ref _frostPending, null);
        if (frame == null) return;
        try
        {
            if (!IsLoaded || Dispatcher.HasShutdownStarted || _frostWant == null ||
                frame.Generation != _glassGeneration || frame.Generation != _frostWant.Generation)
                return;

            _backdropCapturedAt = frame.CapturedAt;
            _backdropCaptureRect = frame.Rect;
            _activeFrostBandDip = frame.MarginDip;
            _hasBackdropFrame = true;
            UpdateIslandShape();
            if (!UpdateBackdropPlacement()) return;

            Image incoming = _backdropFrontIsPrimary ? BackdropImageNext : BackdropImage;
            Image outgoing = _backdropFrontIsPrimary ? BackdropImage : BackdropImageNext;
            int incomingIndex = _backdropFrontIsPrimary ? 1 : 0;
            WriteableBitmap? bitmap = _backdropBitmaps[incomingIndex];
            if (bitmap == null || bitmap.PixelWidth != frame.Width || bitmap.PixelHeight != frame.Height)
            {
                bitmap = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null);
                _backdropBitmaps[incomingIndex] = bitmap;
                incoming.Source = bitmap;
            }
            byte[] presentationPixels = frame.Pixels;
            if (_glassLens == null)
            {
                // Atoll uses a lighter blur when its shader is unavailable because CPU refraction
                // already bends the sharp capture before it is frosted.
                if (BackdropImage.Effect is BlurEffect primaryBlur) primaryBlur.Radius = 6;
                if (BackdropImageNext.Effect is BlurEffect secondaryBlur) secondaryBlur.Radius = 6;
                var dpi = VisualTreeHelper.GetDpi(Island);
                double pixelScaleX = frame.Width / (double)frame.Rect.Width;
                double pixelScaleY = frame.Height / (double)frame.Rect.Height;
                double x0 = (frame.CapturedAt.X - frame.Rect.Left) * pixelScaleX;
                double y0 = (frame.CapturedAt.Y - frame.Rect.Top) * pixelScaleY;
                double islandWidth = Island.ActualWidth * dpi.DpiScaleX * pixelScaleX;
                double islandHeight = Island.ActualHeight * dpi.DpiScaleY * pixelScaleY;
                double radius = Math.Min(18, Island.ActualHeight / 2) *
                    Math.Min(dpi.DpiScaleX * pixelScaleX, dpi.DpiScaleY * pixelScaleY);
                presentationPixels = LiquidGlassRefraction.Refract(frame.Pixels,
                    frame.Width, frame.Height, x0, y0, islandWidth, islandHeight, radius);
            }

            bitmap.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height),
                presentationPixels, frame.Width * 4, 0);

            _backdropFrontIsPrimary = !_backdropFrontIsPrimary;
            Panel.SetZIndex(incoming, 2);
            Panel.SetZIndex(outgoing, 1);
            incoming.BeginAnimation(OpacityProperty, null);
            outgoing.BeginAnimation(OpacityProperty, null);

            if (Motion.Reduced)
            {
                incoming.Opacity = 1;
                outgoing.Opacity = 0;
            }
            else
            {
                incoming.Opacity = 0;
                outgoing.Opacity = 1;
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                double elapsed = _lastBackdropShownAt == 0 ? 0 :
                    (now - _lastBackdropShownAt) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                _lastBackdropShownAt = now;
                double fadeMs = Math.Min(150, elapsed * 0.8);
                if (_state == IslandState.Compact || fadeMs < 16)
                {
                    incoming.Opacity = 1;
                    outgoing.Opacity = 0;
                }
                else
                {
                    int fadeId = ++_backdropFadeId;
                    var fadeIn = new DoubleAnimation(1, TimeSpan.FromMilliseconds(fadeMs))
                    { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                    var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(fadeMs))
                    { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                    fadeIn.Completed += (_, _) =>
                    {
                        if (fadeId != _backdropFadeId) return;
                        incoming.BeginAnimation(OpacityProperty, null);
                        outgoing.BeginAnimation(OpacityProperty, null);
                        incoming.Opacity = 1;
                        outgoing.Opacity = 0;
                    };
                    incoming.BeginAnimation(OpacityProperty, fadeIn);
                    outgoing.BeginAnimation(OpacityProperty, fadeOut);
                }
            }

            if (_glassLens != null)
            {
                BackdropLensImage.BeginAnimation(OpacityProperty, null);
                BackdropLensImage.Source = bitmap;
                _glassLens.Clear = new ImageBrush(bitmap) { Stretch = Stretch.Fill };
                double band = FrostBandDip;
                double radius = Math.Min(18, Island.ActualHeight / 2);
                double bend = Math.Max(6, Math.Min(Island.ActualHeight * 0.4, 20));
                _glassLens.Geometry = new Point4D(Island.ActualWidth + 2 * band,
                    Island.ActualHeight + 2 * band, band, radius);
                _glassLens.Lens = new Point4D(bend, -bend * 1.1, -0.8, 1.6);
                _glassLens.Light = new Point4D(-0.3, -0.95, 0.1, 0);
                BackdropLensImage.Opacity = Motion.Reduced ? 1 : 0;
                if (!Motion.Reduced)
                    BackdropLensImage.BeginAnimation(OpacityProperty,
                        new DoubleAnimation(1, TimeSpan.FromMilliseconds(130))
                        { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            }
            else
            {
                BackdropLensImage.Visibility = Visibility.Collapsed;
            }

        }
        finally
        {
            _frostFree.Enqueue(frame);
        }
    }

    private static bool IsInside<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null)
        {
            if (element is T) return true;
            element = element is Visual
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }
        return false;
    }

    private void Island_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Buttons and the RubberStack own their own pointer gestures.
        if (IsInside<RubberStack>(e.OriginalSource as DependencyObject) ||
            IsInside<ButtonBase>(e.OriginalSource as DependencyObject))
        {
            _pressed = false;
            return;
        }

        _pressed = true;
        _dragging = false;
        _pressPoint = e.GetPosition(this);
        _dragOrigin = new Point(IslandShift.X, IslandShift.Y);
        _dragDelta = default;
    }

    private void Island_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;

        Point current = e.GetPosition(this);
        _dragDelta = current - _pressPoint;
        if (!_dragging)
        {
            if (_dragDelta.Length < DragThreshold) return;
            _dragging = true;
            Island.CaptureMouse();
            ResetReach();
        }

        _leanX.AnimateTo(Math.Clamp(-_dragDelta.Y * 0.035, -5, 5));
        _leanY.AnimateTo(Math.Clamp(_dragDelta.X * 0.025, -4, 4));

        // A deliberate vertical swipe changes the island state; ordinary movement repositions it.
        bool swipe = Math.Abs(_dragDelta.Y) >= SwipeThreshold && Math.Abs(_dragDelta.X) < 60;
        if (!swipe)
        {
            double maxX = Math.Max(0, (Width - Island.ActualWidth) / 2 - 12);
            double maxY = Math.Max(0, Height - Island.ActualHeight - 24);
            IslandShift.X = Math.Clamp(_dragOrigin.X + _dragDelta.X, -maxX, maxX);
            IslandShift.Y = Math.Clamp(_dragOrigin.Y + _dragDelta.Y, 0, maxY);
            ShadowShift.X = IslandShift.X;
            ShadowShift.Y = IslandShift.Y;
            UpdateBackdropPlacement();
        }
    }

    private void Island_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        if (!_dragging) return;

        bool swipe = Math.Abs(_dragDelta.Y) >= SwipeThreshold && Math.Abs(_dragDelta.X) < 60;
        if (Island.IsMouseCaptured) Island.ReleaseMouseCapture();
        _dragging = false;
        _leanX.AnimateTo(0);
        _leanY.AnimateTo(0);

        if (swipe)
        {
            IslandShift.X = _dragOrigin.X;
            IslandShift.Y = _dragOrigin.Y;
            ShadowShift.X = IslandShift.X;
            ShadowShift.Y = IslandShift.Y;
            UpdateBackdropPlacement();
            if (_dragDelta.Y > 0 && _state == IslandState.Compact) Expand();
            else if (_dragDelta.Y < 0 && _state == IslandState.Expanded) Collapse();
            e.Handled = true;
        }
    }


    private void Island_ManipulationStarting(object sender, ManipulationStartingEventArgs e)
    {
        e.ManipulationContainer = Root;
        e.Mode = ManipulationModes.Translate;
        e.Handled = true;
    }

    private void Island_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
    {
        var movement = e.DeltaManipulation.Translation;
        double maxX = Math.Max(0, (Width - Island.ActualWidth) / 2 - 12);
        double maxY = Math.Max(0, Height - Island.ActualHeight - 24);
        IslandShift.X = Math.Clamp(IslandShift.X + movement.X, -maxX, maxX);
        IslandShift.Y = Math.Clamp(IslandShift.Y + movement.Y, 0, maxY);
        ShadowShift.X = IslandShift.X;
        ShadowShift.Y = IslandShift.Y;
        UpdateBackdropPlacement();
        _leanX.AnimateTo(Math.Clamp(-movement.Y * 0.8, -5, 5));
        _leanY.AnimateTo(Math.Clamp(movement.X * 0.8, -4, 4));
        e.Handled = true;
    }

    private void Island_ManipulationCompleted(object sender, ManipulationCompletedEventArgs e)
    {
        _leanX.AnimateTo(0);
        _leanY.AnimateTo(0);
        var velocity = e.FinalVelocities.LinearVelocity;
        if (Math.Abs(velocity.Y) > 0.8 && Math.Abs(velocity.X) < 0.9)
        {
            if (velocity.Y > 0 && _state == IslandState.Compact) Expand();
            else if (velocity.Y < 0 && _state == IslandState.Expanded) Collapse();
        }
        e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
