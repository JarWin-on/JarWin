using System.Diagnostics;
using System.Windows.Threading;

namespace JarWin.Atoll.Animation;

/// <summary>
/// Small critically damped spring integrator for animating WPF values.
/// Runs only while a value is moving; no permanent render loop.
/// </summary>
public sealed class SpringAnimator
{
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private double _velocity;

    public double Value { get; private set; }
    public double Target { get; private set; }
    public double Stiffness { get; set; } = 340;
    public double Damping { get; set; } = 30;
    public event Action<double>? Updated;
    public event Action? Completed;

    public SpringAnimator(double initialValue)
    {
        Value = Target = initialValue;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _timer.Tick += OnTick;
    }

    public void AnimateTo(double target)
    {
        Target = target;
        if (!_timer.IsEnabled)
        {
            _clock.Restart();
            _timer.Start();
        }
    }

    public void SnapTo(double value)
    {
        _timer.Stop();
        _clock.Stop();
        Value = Target = value;
        _velocity = 0;
        Updated?.Invoke(Value);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var dt = Math.Clamp(_clock.Elapsed.TotalSeconds, 0.001, 0.04);
        _clock.Restart();

        // Semi-implicit Euler with small substeps for stability.
        var steps = Math.Max(1, (int)Math.Ceiling(dt / 0.004));
        var h = dt / steps;
        for (var i = 0; i < steps; i++)
        {
            var acceleration = Stiffness * (Target - Value) - Damping * _velocity;
            _velocity += acceleration * h;
            Value += _velocity * h;
        }

        if (Math.Abs(Target - Value) < 0.15 && Math.Abs(_velocity) < 0.5)
        {
            Value = Target;
            _velocity = 0;
            _timer.Stop();
            _clock.Stop();
            Updated?.Invoke(Value);
            Completed?.Invoke();
            return;
        }

        Updated?.Invoke(Value);
    }
}
