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

    private readonly SpringAnimator _leadX = new(0) { Stiffness = 240, Damping = 15 };
    private readonly SpringAnimator _leadY = new(0) { Stiffness = 240, Damping = 15 };
    private readonly SpringAnimator _pullX = new(0) { Stiffness = 85, Damping = 13 };
    private readonly SpringAnimator _pullY = new(0) { Stiffness = 85, Damping = 13 };
    private readonly SpringAnimator _leanX = new(0) { Stiffness = 190, Damping = 16 };
    private readonly SpringAnimator _leanY = new(0) { Stiffness = 190, Damping = 16 };

    private IslandState _state = IslandState.Compact;
    private bool _pointerInside;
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
    private const double FrostBandDip = 24;
    private GlassEffect? _glassLens;

    public MainWindow()
    {
        InitializeComponent();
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
        _contentOpacityAnimator.Completed += () =>
        {
            if (_state == IslandState.Compact)
            {
                ExpandedContent.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Visible;
            }
        };

        foreach (var spring in new[] { _leadX, _leadY, _pullX, _pullY })
            spring.Updated += _ => UpdateIslandShape();
        _leanX.Updated += value => IslandSkew.AngleX = value;
        _leanY.Updated += value => IslandSkew.AngleY = value;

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
            _glassTimer.Interval = TimeSpan.FromMilliseconds(_dragging || _state == IslandState.Expanded ? 50 : 220);
            await CaptureBackdropAsync();
        };
        Closed += (_, _) =>
        {
            _glassTimer.Stop();
            CaptureService.Dispose();
            MagCapture.MarkClean();
            MagCapture.Shutdown();
        };
    }

    private void ExpandButton_Click(object sender, RoutedEventArgs e) => Expand();
    private void CollapseButton_Click(object sender, RoutedEventArgs e) => Collapse();

    private void Expand()
    {
        if (_state == IslandState.Expanded) return;
        _state = IslandState.Expanded;
        _leadX.AnimateTo(0);
        _leadY.AnimateTo(0);
        _pullX.AnimateTo(0);
        _pullY.AnimateTo(0);
        ExpandedContent.Visibility = Visibility.Visible;
        ExpandedContent.IsHitTestVisible = true;
        CompactView.Visibility = Visibility.Collapsed;
        _widthAnimator.AnimateTo(620);
        _heightAnimator.AnimateTo(360);
        _contentOpacityAnimator.AnimateTo(1);
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.015, TimeSpan.FromMilliseconds(180)) { AutoReverse = true });
    }

    private void Collapse()
    {
        if (_state == IslandState.Compact) return;
        _state = IslandState.Compact;
        _contentOpacityAnimator.AnimateTo(0);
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

    private void Island_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateIslandShape();

    private void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _pointerInside = true;
        UpdateReach(e.GetPosition(Island));
    }

    private void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        _pointerInside = false;
        _leadX.AnimateTo(0);
        _leadY.AnimateTo(0);
        _pullX.AnimateTo(0);
        _pullY.AnimateTo(0);
        _leanX.AnimateTo(0);
        _leanY.AnimateTo(0);
    }

    private void UpdateReach(Point pointer)
    {
        if (_dragging || _state != IslandState.Compact || !_pointerInside) return;

        double width = Island.ActualWidth;
        double height = Island.ActualHeight;
        if (width <= 0 || height <= 0) return;

        // Find the closest point on the rounded pill's perimeter.
        double x = Math.Clamp(pointer.X, 0, width);
        double y = Math.Clamp(pointer.Y, 0, height);
        var candidates = new[]
        {
            new Point(x, 0), new Point(x, height),
            new Point(0, y), new Point(width, y)
        };
        Point edge = candidates.OrderBy(p => (p - pointer).LengthSquared).First();
        Vector delta = edge - pointer;
        double distance = delta.Length;
        if (distance > 42) delta *= 42 / distance;
        delta *= 0.38;

        _leadX.AnimateTo(edge.X);
        _leadY.AnimateTo(edge.Y);
        _pullX.AnimateTo(delta.X);
        _pullY.AnimateTo(delta.Y);
    }

    private void UpdateIslandShape()
    {
        double width = Island.ActualWidth;
        double height = Island.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double radius = Math.Min(18, height / 2);
        var points = new List<Point>(100);

        void Add(double x, double y)
        {
            double dx = x - _leadX.Value;
            double dy = y - _leadY.Value;
            double spread = 22 + height * 0.75;
            double d2 = (dx * dx + dy * dy) / (spread * spread);
            double influence = 1 / (1 + d2 * (1 + 0.6 * d2));
            points.Add(new Point(x + _pullX.Value * influence, y + _pullY.Value * influence));
        }

        void Arc(double cx, double cy, double start, double end)
        {
            const int count = 10;
            for (int i = 0; i <= count; i++)
            {
                double angle = (start + (end - start) * i / count) * Math.PI / 180;
                Add(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle));
            }
        }

        Arc(width - radius, radius, -90, 0);
        for (double y = radius + 3; y < height - radius; y += 3) Add(width, y);
        Arc(width - radius, height - radius, 0, 90);
        for (double x = width - radius - 3; x > radius; x -= 3) Add(x, height);
        Arc(radius, height - radius, 90, 180);
        for (double y = height - radius - 3; y > radius; y -= 3) Add(0, y);
        Arc(radius, radius, 180, 270);
        for (double x = radius + 3; x < width - radius; x += 3) Add(x, 0);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            if (points.Count > 0)
            {
                context.BeginFigure(points[0], true, true);
                context.PolyLineTo(points.Skip(1).ToArray(), true, false);
            }
        }
        geometry.Freeze();
        IslandShape.Data = geometry;
        var expandedClip = geometry.Clone();
        expandedClip.Transform = new TranslateTransform(FrostBandDip, FrostBandDip);
        BackdropBlurHost.Clip = expandedClip.Clone();
        BackdropLensImage.Clip = expandedClip;
    }


    private async Task CaptureBackdropAsync()
    {
        if (_glassCapturePending || !IsLoaded || !IsVisible || !Island.IsVisible ||
            Island.ActualWidth <= 0 || Island.ActualHeight <= 0)
            return;

        _glassCapturePending = true;
        try
        {
            Point top = Island.PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(Island);
            int marginX = (int)Math.Ceiling(FrostBandDip * dpi.DpiScaleX);
            int marginY = (int)Math.Ceiling(FrostBandDip * dpi.DpiScaleY);
            var rect = new Drawing.Rectangle(
                (int)Math.Round(top.X) - marginX,
                (int)Math.Round(top.Y) - marginY,
                Math.Max(1, (int)Math.Round((Island.ActualWidth + FrostBandDip * 2) * dpi.DpiScaleX)),
                Math.Max(1, (int)Math.Round((Island.ActualHeight + FrostBandDip * 2) * dpi.DpiScaleY)));

            IntPtr islandHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var bitmap = await Task.Run(() => DesktopGlassCapture.Capture(islandHandle, rect));
            if (IsLoaded && !Dispatcher.HasShutdownStarted && DesktopGlassCapture.LastFrameChanged)
            {
                // Hand off between two image layers: the newest frame fades over the previous one,
                // matching Atoll's two-layer frost presentation instead of replacing it abruptly.
                Image incoming = _backdropFrontIsPrimary ? BackdropImageNext : BackdropImage;
                Image outgoing = _backdropFrontIsPrimary ? BackdropImage : BackdropImageNext;
                Panel.SetZIndex(incoming, 2);
                Panel.SetZIndex(outgoing, 1);
                incoming.BeginAnimation(OpacityProperty, null);
                incoming.Source = bitmap;
                incoming.Opacity = 0;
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
                _backdropFrontIsPrimary = !_backdropFrontIsPrimary;

                if (_glassLens != null)
                {
                    BackdropLensImage.BeginAnimation(OpacityProperty, null);
                    BackdropLensImage.Source = bitmap;
                    _glassLens.Clear = new ImageBrush(bitmap) { Stretch = Stretch.Fill };
                    double bandPixels = FrostBandDip * dpi.DpiScaleX / 2.0;
                    double radiusPixels = Math.Min(18, Island.ActualHeight / 2) * dpi.DpiScaleX / 2.0;
                    double bend = Math.Max(6, Math.Min(bitmap.PixelHeight * 0.4, 20));
                    _glassLens.Geometry = new Point4D(bitmap.PixelWidth, bitmap.PixelHeight, bandPixels, radiusPixels);
                    _glassLens.Lens = new Point4D(bend, -bend * 1.1, -0.8, 1.6);
                    _glassLens.Light = new Point4D(-0.3, -0.95, 0.1, 0);
                    BackdropLensImage.Opacity = 0;
                    BackdropLensImage.BeginAnimation(OpacityProperty,
                        new DoubleAnimation(1, TimeSpan.FromMilliseconds(130))
                        {
                            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                        });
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
        if (_pointerInside) UpdateReach(e.GetPosition(Island));
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;

        Point current = e.GetPosition(this);
        _dragDelta = current - _pressPoint;
        if (!_dragging)
        {
            if (_dragDelta.Length < DragThreshold) return;
            _dragging = true;
            Island.CaptureMouse();
            _leadX.AnimateTo(0);
            _leadY.AnimateTo(0);
            _pullX.AnimateTo(0);
            _pullY.AnimateTo(0);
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
