using System.Diagnostics;
using System.Windows.Threading;
using JarWin.Atoll.Services;

namespace JarWin.Atoll.Animation;

/// <summary>
/// WPF dispatcher adapter around the original Atoll Spring integrator.
/// It schedules frames only while the spring is moving.
/// </summary>
public sealed class SpringAnimator
{
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private readonly Spring _spring;

    public double Value => _spring.Value;
    public double Target => _spring.Target;
    public double Stiffness { get => _spring.Stiffness; set => _spring.Stiffness = value; }
    public double Damping { get => _spring.Damping; set => _spring.Damping = value; }
    public event Action<double>? Updated;
    public event Action? Completed;

    public SpringAnimator(double initialValue)
    {
        _spring = new Spring(initialValue);
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _timer.Tick += OnTick;
    }

    public void AnimateTo(double target)
    {
        if (Motion.Reduced)
        {
            SnapTo(target);
            Completed?.Invoke();
            return;
        }

        _spring.Target = target;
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
        _spring.Snap(value);
        Updated?.Invoke(Value);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        double dt = Math.Clamp(_clock.Elapsed.TotalSeconds, 0.001, 0.04);
        _clock.Restart();
        _spring.Step(dt);

        if (_spring.IsSettled)
        {
            _spring.Snap(_spring.Target);
            _timer.Stop();
            _clock.Stop();
            Updated?.Invoke(Value);
            Completed?.Invoke();
            return;
        }

        Updated?.Invoke(Value);
    }
}
