using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

public partial class MainWindow
{
    /// <summary>One continuous Organizer page; it grows with its content like the original Atoll pages.</summary>
    private Action OrganizerWidget(Grid body)
    {
        bool pageMode = ReferenceEquals(body, OrganizerPage);
        var stack = new StackPanel();
        body.Children.Add(stack);

        var toolsPanel = new Border
        {
            Style = (Style)FindResource("Tile"),
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(12)
        };
        var toolsStack = new StackPanel();
        var toolsTitle = new TextBlock
        {
            Text = L.T("Инструменты"),
            Style = (Style)FindResource("Caption"),
            Margin = new Thickness(0, 0, 0, 8)
        };
        toolsStack.Children.Add(toolsTitle);
        var tools = new WrapPanel { Margin = new Thickness(-4, -2, -4, -4) };
        foreach (var (id, label, glyph, tint) in new[]
        {
            ("region", L.T("Вырезать область"), "\\uE7A7", Acc(0xFF, 0x9F, 0x0A)),
            ("ocr", L.T("Текст с картинки"), "\\uE8A5", Acc(0xFF, 0x9F, 0x0A)),
            ("qr", L.T("QR-код"), "\\uE8A9", Acc(0xFF, 0x9F, 0x0A))
        })
        {
            var button = new Button
            {
                Style = (Style)FindResource("WideAction"),
                Tag = glyph,
                Background = tint,
                Content = label,
                Width = 174,
                Margin = new Thickness(4)
            };
            button.Click += async (_, _) => await RunAction(id);
            tools.Children.Add(button);
        }
        toolsStack.Children.Add(tools);
        toolsPanel.Child = toolsStack;
        stack.Children.Add(toolsPanel);

        var sections = new (string Id, string Title, Func<Grid, Action> Build, double Height)[]
        {
            ("notes", L.T("Заметки"), page =>
            {
                var previous = _buildSize;
                _buildSize = WidgetSize.Large;
                try { return NotesWidget(page); }
                finally { _buildSize = previous; }
            }, 150),
            ("timer", L.T("Таймер"), OrganizerTimerWidget, 110),
            ("stopwatch", L.T("Секундомер"), page => StopwatchWidget(page, big: true), 120),
        };
        var updates = new List<Action>();

        foreach (var section in sections)
        {
            var content = new Grid { MinHeight = section.Height };
            var inner = new StackPanel();
            var heading = new TextBlock
            {
                Text = section.Title,
                Style = (Style)FindResource("Caption"),
                Margin = new Thickness(0, 0, 0, 10),
                VerticalAlignment = VerticalAlignment.Center
            };
            inner.Children.Add(heading);
            inner.Children.Add(content);
            var panel = new Border
            {
                Style = (Style)FindResource("Tile"),
                Margin = new Thickness(0, 0, 0, 10),
                Child = inner
            };

            if (pageMode && section.Id is "timer" or "stopwatch")
            {
                var desktopId = section.Id == "timer" ? OrganizerTimerWidgetId : OrganizerStopwatchWidgetId;
                var pin = Pill(IsOrganizerItemPinned(desktopId) ? L.T("Убрать с экрана") : L.T("На рабочий стол"), () =>
                {
                    ToggleOrganizerDesktopItem(desktopId);
                    RenderOrganizerPage(rebuild: true);
                }, null, double.NaN, 26);
                var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                DockPanel.SetDock(pin, Dock.Right);
                inner.Children.Remove(heading);
                header.Children.Add(pin);
                header.Children.Add(heading);
                inner.Children.Insert(0, header);
            }

            stack.Children.Add(panel);
            try
            {
                updates.Add(section.Build(content));
            }
            catch (Exception ex)
            {
                Log.Write($"organizer: build {section.Id}: {ex}");
                content.Children.Clear();
                var error = new TextBlock
                {
                    Text = L.T("Не удалось загрузить раздел. Подробности записаны в журнал."),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 4)
                };
                error.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
                content.Children.Add(error);
                updates.Add(() => { });
            }
        }

        return () =>
        {
            foreach (var update in updates)
                try { update(); }
                catch (Exception ex) { Log.Write("organizer: refresh: " + ex); }
        };
    }

    /// <summary>A configurable duration timer; the date-based countdown feature is intentionally removed.</summary>
    private Action OrganizerTimerWidget(Grid body)
    {
        var accent = Acc(0xFF, 0x9F, 0x0A);
        var heading = Caption("\uE916", L.T("Таймер"), accent);
        var display = W("05:00", 30, FontWeights.Light, null, big: true);
        display.Margin = new Thickness(0, 6, 0, 8);
        var (minutesBox, minutes) = Field(L.T("Минуты"));
        var (secondsBox, seconds) = Field(L.T("Секунды"));
        minutesBox.Width = 105;
        secondsBox.Width = 105;
        minutesBox.Margin = new Thickness(0, 0, 8, 8);
        secondsBox.Margin = new Thickness(0, 0, 8, 8);
        minutes.Text = "5";
        seconds.Text = "0";

        Button start = null!;
        start = Pill(L.T("Старт"), Toggle, accent, 82, 32);
        var reset = Pill(L.T("Сбросить"), () => _timer.Reset(), null, 92, 32);
        var quick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var m in new[] { 5, 10, 25 })
            quick.Children.Add(Pill($"{m} мин", () => SetDuration(TimeSpan.FromMinutes(m)), null, double.NaN, 27));

        var controls = new StackPanel();
        controls.Children.Add(heading);
        controls.Children.Add(display);
        var fields = new StackPanel { Orientation = Orientation.Horizontal };
        fields.Children.Add(minutesBox);
        fields.Children.Add(secondsBox);
        controls.Children.Add(fields);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(start);
        reset.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(reset);
        controls.Children.Add(buttons);
        controls.Children.Add(quick);
        body.Children.Add(controls);

        void SetDuration(TimeSpan duration)
        {
            if (Settings.ReadOnly) return;
            if (_timer.Running) _timer.Pause();
            if (_timer.Kind != TimerKind.Timer) _timer.SetKind(TimerKind.Timer);
            _timer.SetDuration(duration);
            minutes.Text = ((int)duration.TotalMinutes).ToString(Loc.Culture);
            seconds.Text = duration.Seconds.ToString(Loc.Culture);
            Refresh();
        }

        void Toggle()
        {
            if (Settings.ReadOnly) return;
            if (_timer.Running) _timer.Pause();
            else if (_timer.Active) _timer.Start();
            else
            {
                if (!int.TryParse(minutes.Text, out var mm) || !int.TryParse(seconds.Text, out var ss) ||
                    mm < 0 || ss < 0 || ss > 59 || mm > 999 || mm == 0 && ss == 0)
                {
                    display.Text = L.T("Проверьте время");
                    return;
                }
                SetDuration(TimeSpan.FromMinutes(mm) + TimeSpan.FromSeconds(ss));
                _timer.Start();
            }
            Refresh();
        }

        void Refresh()
        {
            display.Text = _timer.Kind == TimerKind.Timer && _timer.Active ? _timer.Display
                : _timer.Running ? _timer.Display
                : L.T("Готов к запуску");
            start.Content = _timer.Running ? L.T("Пауза") : _timer.Active ? L.T("Продолжить") : L.T("Старт");
            minutes.IsEnabled = !Settings.ReadOnly && !_timer.Running;
            seconds.IsEnabled = !Settings.ReadOnly && !_timer.Running;
        }

        Refresh();
        return Refresh;
    }
}
