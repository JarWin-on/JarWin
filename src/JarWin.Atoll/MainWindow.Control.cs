using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>Clean desktop and power actions in the System page control centre.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _controlTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private Button? _cleanDesktopButton;

    private void InitControlCenter()
    {
        _cleanDesktopButton = AddPower("", L.T("Чистый стол"), () => SetCleanDesktop(!_settings.CleanDesktop));
        UpdateCleanDesktopButton();

        AddPower("", L.T("Блокировка"), () => Native.LockWorkStation());
        AddPower("", L.T("Сон"), ControlCenter.Sleep);
        AddPower("", L.T("Перезагрузка"), () => { if (ConfirmPower(L.T("Перезагрузить компьютер?"))) ControlCenter.Restart(); });
        AddPower("", L.T("Выключение"), () => { if (ConfirmPower(L.T("Выключить компьютер?"))) ControlCenter.ShutDown(); });

        _controlTimer.Tick += async (_, _) => await Measure("control", RefreshControlsAsync);
        IsVisibleChanged += (_, _) => UpdateControlTimer();
        SystemPage.IsVisibleChanged += (_, _) => UpdateControlTimer();

        if (_settings.CleanDesktop && !IsToolRun) CleanDesktop.Apply(true, _settings.TaskbarWasAutoHide, _settings.IconsWereVisible);
    }

    private void UpdateControlTimer()
    {
        if (SystemPage.IsVisible) { _controlTimer.Start(); _ = RefreshControlsAsync(); }
        else _controlTimer.Stop();
    }

    private bool ConfirmPower(string question) =>
        MessageBox.Show(this, question, "JarWin", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private Button AddPower(string glyph, string label, Action click)
    {
        var b = new Button { Style = (Style)FindResource("GhostPill"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0) };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(text);
        b.Content = content;
        b.Tag = text;
        b.Click += (_, _) => { if (!Settings.ReadOnly) click(); };
        PowerButtons.Children.Add(b);
        return b;
    }

    private void UpdateCleanDesktopButton()
    {
        if (_cleanDesktopButton?.Tag is TextBlock label)
            label.Text = _settings.CleanDesktop ? L.T("Чистый стол") + " ✓" : L.T("Чистый стол");
    }

    private Task RefreshControlsAsync()
    {
        var battery = ControlCenter.Battery();
        BatteryLine.Visibility = battery == null ? Visibility.Collapsed : Visibility.Visible;
        if (battery is { } b)
            BatteryLine.Text = b.Charging ? L.F("Батарея {0}% · заряжается", b.Percent) : L.F("Батарея {0}%", b.Percent);
        return Task.CompletedTask;
    }

    // ------------------------------------------------------------------ clean desktop

    private void SetCleanDesktop(bool on)
    {
        if (on && !_settings.CleanDesktop)
        {
            // remember the user's own choices, to give exactly them back later
            _settings.TaskbarWasAutoHide = CleanDesktop.TaskbarAutoHide;
            _settings.IconsWereVisible = CleanDesktop.IconsVisible;
        }
        _settings.CleanDesktop = on;
        _settings.Save();
        CleanDesktop.Apply(on, _settings.TaskbarWasAutoHide, _settings.IconsWereVisible);
        CleanDesktopSwitch.IsChecked = on;
        UpdateCleanDesktopButton();
        ShowToastIfCompact("", on ? L.T("Чистый рабочий стол включён") : L.T("Значки рабочего стола вернулись"));
    }

    private void CleanDesktopSwitch_Click(object sender, RoutedEventArgs e) => SetCleanDesktop(CleanDesktopSwitch.IsChecked == true);

    /// <summary>On exit: give the desktop icons back.</summary>
    private void ShutdownControlCenter()
    {
        if (_settings.CleanDesktop) CleanDesktop.Apply(false, _settings.TaskbarWasAutoHide, _settings.IconsWereVisible);
    }
}
