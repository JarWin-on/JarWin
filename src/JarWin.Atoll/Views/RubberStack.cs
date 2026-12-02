using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace JarWin.Atoll.Views;

/// <summary>
/// A tab row with a single spring-driven glass pill. The two edges use different
/// spring constants so the pill stretches while travelling between tabs.
/// The pill can also be dragged and snaps to the nearest tab.
/// </summary>
public sealed class RubberStack : StackPanel
{
    private sealed class Spring(double value)
    {
        public double Value = value;
        public double Velocity;
        public double Target = value;

        public void Step(double dt, double stiffness, double damping)
        {
            var acceleration = (Target - Value) * stiffness - Velocity * damping;
            Velocity += acceleration * dt;
            Value += Velocity * dt;
        }

        public bool Settled => Math.Abs(Target - Value) < 0.15 && Math.Abs(Velocity) < 1.0;
    }

    private readonly Spring _leading = new(0);
    private readonly Spring _trailing = new(0);
    private Rect _selectedBounds;
    private bool _placed;
    private bool _animating;
    private bool _pressed;
    private bool _dragging;
    private double _pressX;
    private double _dragCenter;
    private double _lastFrame;
    private readonly SolidColorBrush _pillFill = new(Color.FromArgb(0x26, 255, 255, 255));
    private readonly Pen _pillRim = new(new SolidColorBrush(Color.FromArgb(0x42, 255, 255, 255)), 1);

    public double PillRadius { get; set; } = 14;
    public bool Rim { get; set; }

    public RubberStack()
    {
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnTabChecked));
        Loaded += (_, _) => Retarget(true);
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) StopAnimation();
            else Retarget(true);
        };
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is RadioButton tab && ReferenceEquals(tab.Parent, this))
            Retarget(false);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var result = base.ArrangeOverride(arrangeSize);
        Dispatcher.BeginInvoke(RetargetAfterLayout, System.Windows.Threading.DispatcherPriority.Render);
        return result;
    }

    private void RetargetAfterLayout() => Retarget(!_placed);

    private Rect BoundsOf(FrameworkElement element)
    {
        if (!element.IsArrangeValid || element.ActualWidth <= 0 || element.ActualHeight <= 0)
            return Rect.Empty;

        try
        {
            return new Rect(element.TranslatePoint(new Point(0, 0), this),
                new Size(element.ActualWidth, element.ActualHeight));
        }
        catch (InvalidOperationException)
        {
            return Rect.Empty;
        }
    }

    private void Retarget(bool snap)
    {
        if (_dragging) return;

        var selected = Children.OfType<RadioButton>().FirstOrDefault(tab => tab.IsChecked == true && tab.IsVisible);
        if (selected is null) return;

        var bounds = BoundsOf(selected);
        if (bounds.IsEmpty) return;

        double from = bounds.Left;
        double to = bounds.Right;
        _selectedBounds = bounds;

        if (snap || !_placed)
        {
            _leading.Value = _leading.Target = from;
            _trailing.Value = _trailing.Target = to;
            _leading.Velocity = _trailing.Velocity = 0;
            _placed = true;
            InvalidateVisual();
            return;
        }

        double direction = Math.Sign((from + to) - (_leading.Value + _trailing.Value));
        _leading.Target = from;
        _trailing.Target = to;

        // The leading edge is firm; the trailing edge lags behind to create the rubber stretch.
        if (direction >= 0)
        {
            _leadingStep = 150;
            _trailingStep = 640;
        }
        else
        {
            _leadingStep = 640;
            _trailingStep = 150;
        }

        StartAnimation();
    }

    private double _leadingStep = 640;
    private double _trailingStep = 150;

    private void StartAnimation()
    {
        if (_animating || !IsVisible) { InvalidateVisual(); return; }
        _animating = true;
        _lastFrame = 0;
        CompositionTarget.Rendering += OnRendering;
    }

    private void StopAnimation()
    {
        if (!_animating) return;
        _animating = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        double now = ((RenderingEventArgs)e).RenderingTime.TotalSeconds;
        if (_lastFrame == now) return;
        double dt = _lastFrame == 0 ? 1.0 / 60 : Math.Clamp(now - _lastFrame, 0.001, 1.0 / 30);
        _lastFrame = now;

        int steps = 4;
        for (int i = 0; i < steps; i++)
        {
            _leading.Step(dt / steps, _leadingStep, 38);
            _trailing.Step(dt / steps, _trailingStep, 16);
        }

        InvalidateVisual();
        if (!_dragging && _leading.Settled && _trailing.Settled)
        {
            _leading.Value = _leading.Target;
            _trailing.Value = _trailing.Target;
            StopAnimation();
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!_placed || _selectedBounds.IsEmpty) return;

        double left = Math.Min(_leading.Value, _trailing.Value);
        double width = Math.Max(24, Math.Abs(_trailing.Value - _leading.Value));
        double restWidth = Math.Max(1, _selectedBounds.Width);
        double height = _selectedBounds.Height *
            Math.Clamp(1 / Math.Sqrt(width / restWidth), 0.68, 1.08);
        double centerY = _selectedBounds.Top + _selectedBounds.Height / 2;
        var rect = new Rect(left, centerY - height / 2, width, height);
        double radius = Math.Min(PillRadius, height / 2);

        var fill = TryFindResource("ChipBg") as Brush ?? _pillFill;
        dc.DrawRoundedRectangle(fill, Rim ? _pillRim : null, rect, radius, radius);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        _pressed = true;
        _dragging = false;
        _pressX = e.GetPosition(this).X;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed || !_placed) return;

        double x = e.GetPosition(this).X;
        if (!_dragging)
        {
            if (Math.Abs(x - _pressX) < 5) return;
            _dragging = true;
            CaptureMouse();
        }

        var tabs = Children.OfType<RadioButton>()
            .Where(tab => tab.IsVisible)
            .Select(tab => (Tab: tab, Bounds: BoundsOf(tab)))
            .Where(item => !item.Bounds.IsEmpty)
            .ToList();

        if (tabs.Count == 0) return;

        double min = tabs.Min(item => item.Bounds.Left + item.Bounds.Width / 2);
        double max = tabs.Max(item => item.Bounds.Left + item.Bounds.Width / 2);
        _dragCenter = Rubber(x, min, max);
        double half = _selectedBounds.Width / 2;
        _leading.Target = _dragCenter - half;
        _trailing.Target = _dragCenter + half;
        _leadingStep = _trailingStep = 1100;
        StartAnimation();
    }

    private static double Rubber(double value, double min, double max)
    {
        const double resistance = 46;
        if (value < min) return min - (1 - 1 / ((min - value) * 0.55 / resistance + 1)) * resistance;
        if (value > max) return max + (1 - 1 / ((value - max) * 0.55 / resistance + 1)) * resistance;
        return value;
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        _pressed = false;
        if (!_dragging) return;

        e.Handled = true;
        ReleaseMouseCapture();

        var nearest = Children.OfType<RadioButton>()
            .Where(tab => tab.IsVisible)
            .Select(tab => (Tab: tab, Bounds: BoundsOf(tab)))
            .Where(item => !item.Bounds.IsEmpty)
            .OrderBy(item => Math.Abs(item.Bounds.Left + item.Bounds.Width / 2 - _dragCenter))
            .FirstOrDefault();

        if (nearest.Tab is not null)
            nearest.Tab.IsChecked = true;

        _dragging = false;
        Retarget(false);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragging) return;
        _pressed = false;
        _dragging = false;
        Retarget(false);
    }
}
