using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Animation;
using System.Windows.Threading;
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
    private bool _glassCapturePending;
    private bool _backdropFrontIsPrimary;
    private int _unchangedBackdropFrames;
    private const double FrostBandDip = 28;
    private GlassEffect? _glassLens;
    private readonly TranslateTransform _backdropBlurShift = new();
    private readonly TranslateTransform _backdropLensShift = new();
    private Point _backdropCapturedAt;
    private bool _hasBackdropFrame;
    private bool _backdropCovered;
    private int _glassGeneration;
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
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 0;
            UpdateIslandShape();
            _glassTimer.Start();
        };

        PreviewKeyDown += MainWindow_PreviewKeyDown;
        _glassTimer.Tick += async (_, _) =>
        {
            int cadence = _dragging || _state == IslandState.Expanded ? 50 :
                _unchangedBackdropFrames >= 10 ? 600 : 220;
            _glassTimer.Interval = TimeSpan.FromMilliseconds(cadence);
            await CaptureBackdropAsync();
        };
        Closed += (_, _) =>
        {
            _glassTimer.Stop();
            DesktopGlassCapture.Dispose();
            MagCapture.MarkClean();
            MagCapture.Shutdown();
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

        var expandedClip = geometry.Clone();
        expandedClip.Transform = new TranslateTransform(FrostBandDip, FrostBandDip);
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
            bool covers = Math.Abs(dx) <= FrostBandDip && Math.Abs(dy) <= FrostBandDip;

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

    private async Task CaptureBackdropAsync()
    {
        if (_glassCapturePending || !IsLoaded || !IsVisible || !Island.IsVisible ||
            Island.ActualWidth <= 0 || Island.ActualHeight <= 0)
            return;

        _glassCapturePending = true;
        int captureGeneration = _glassGeneration;
        try
        {
            Point top = Island.PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(Island);
            int marginX = (int)Math.Ceiling(FrostBandDip * dpi.DpiScaleX);
            int marginY = (int)Math.Ceiling(FrostBandDip * dpi.DpiScaleY);
            // The body spring moves the island contents inside the window; sample the matching
            // desktop location so the picture remains stationary relative to the real wallpaper.
            double bodyOffsetX = IslandBodyShift.X * dpi.DpiScaleX;
            double bodyOffsetY = IslandBodyShift.Y * dpi.DpiScaleY;
            Point captureAt = new(top.X + bodyOffsetX, top.Y + bodyOffsetY);
            var rect = new Drawing.Rectangle(
                (int)Math.Round(top.X + bodyOffsetX) - marginX,
                (int)Math.Round(top.Y + bodyOffsetY) - marginY,
                Math.Max(1, (int)Math.Round((Island.ActualWidth + FrostBandDip * 2) * dpi.DpiScaleX)),
                Math.Max(1, (int)Math.Round((Island.ActualHeight + FrostBandDip * 2) * dpi.DpiScaleY)));

            IntPtr islandHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var bitmap = await DesktopGlassCapture.CaptureAsync(islandHandle, rect);
            if (!IsLoaded || Dispatcher.HasShutdownStarted || captureGeneration != _glassGeneration)
                return;

            // Even an identical image may have been captured at a new screen position.
            _backdropCapturedAt = captureAt;
            _hasBackdropFrame = true;
            if (!UpdateBackdropPlacement()) return;

            if (!DesktopGlassCapture.LastFrameChanged)
            {
                _unchangedBackdropFrames++;
                return;
            }

            _unchangedBackdropFrames = 0;
            {
                // Hand off between two image layers: the newest frame fades over the previous one,
                // matching Atoll's two-layer frost presentation instead of replacing it abruptly.
                Image incoming = _backdropFrontIsPrimary ? BackdropImageNext : BackdropImage;
                Image outgoing = _backdropFrontIsPrimary ? BackdropImage : BackdropImageNext;
                Panel.SetZIndex(incoming, 2);
                Panel.SetZIndex(outgoing, 1);
                incoming.BeginAnimation(OpacityProperty, null);
                outgoing.BeginAnimation(OpacityProperty, null);
                incoming.Source = bitmap;
                incoming.Opacity = 0;
                if (Motion.Reduced)
                {
                    incoming.Opacity = 1;
                    outgoing.Opacity = 0;
                }
                else
                {
                    incoming.BeginAnimation(OpacityProperty,
                        new DoubleAnimation(1, TimeSpan.FromMilliseconds(130))
                        {
                            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                        });
                    outgoing.BeginAnimation(OpacityProperty,
                        new DoubleAnimation(0, TimeSpan.FromMilliseconds(130))
                        {
                            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                        });
                }
                _backdropFrontIsPrimary = !_backdropFrontIsPrimary;

                if (_glassLens != null)
                {
                    BackdropLensImage.BeginAnimation(OpacityProperty, null);
                    BackdropLensImage.Source = bitmap;
                    _glassLens.Clear = new ImageBrush(bitmap) { Stretch = Stretch.Fill };
                    // The original Atoll shader geometry is expressed in WPF DIPs, not capture pixels.
                    double band = FrostBandDip;
                    double radius = Math.Min(18, Island.ActualHeight / 2);
                    double bend = Math.Max(6, Math.Min(Island.ActualHeight * 0.4, 20));
                    _glassLens.Geometry = new Point4D(
                        Island.ActualWidth + 2 * band,
                        Island.ActualHeight + 2 * band,
                        band,
                        radius);
                    _glassLens.Lens = new Point4D(bend, -bend * 1.1, -0.8, 1.6);
                    _glassLens.Light = new Point4D(-0.3, -0.95, 0.1, 0);
                    BackdropLensImage.Opacity = 0;
                    if (Motion.Reduced)
                    {
                        BackdropLensImage.Opacity = 1;
                    }
                    else
                    {
                        BackdropLensImage.BeginAnimation(OpacityProperty,
                            new DoubleAnimation(1, TimeSpan.FromMilliseconds(130))
                            {
                                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                            });
                    }
                }
                else
                {
                    BackdropLensImage.Visibility = Visibility.Collapsed;
                }
            }
        }
        catch
        {
            // Keep the last valid frame; capture can briefly fail during display-mode changes.
        }
        finally
        {
            _glassCapturePending = false;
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
