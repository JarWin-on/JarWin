using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using DynamicIsland.Services;

namespace DynamicIsland;

public partial class MainWindow
{
    /// <summary>One continuous organizer surface: tasks, reminders, notes, timer and stopwatch.</summary>
    private Action OrganizerWidget(Grid body)
    {
        var stack = new StackPanel();
        var scroll = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false
        };
        body.Children.Add(scroll);

        var updates = new List<Action>();
        void Section(Func<Grid, Action> build, double minHeight = 0)
        {
            var panel = new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            panel.SetResourceReference(Border.BackgroundProperty, "WFill");
            var content = new Grid { MinHeight = minHeight };
            panel.Child = content;
            stack.Children.Add(panel);
            updates.Add(build(content));
        }

        // All organizer tools are visible in one scrollable surface; there is no tab navigation.
        Section(page => TodoWidget(page, compact: false), 120);
        Section(OrganizerRemindersWidget, 120);
        Section(NotesWidget, 150);
        Section(OrganizerTimerWidget, 110);
        Section(page => StopwatchWidget(page, big: true), 120);

        return () =>
        {
            foreach (var update in updates)
                update();
        };
    }

    /// <summary>Editable personal reminders alongside read-only events from the connected calendar.</summary>
    private Action OrganizerRemindersWidget(Grid body)
    {
        var accent = Acc(0x0A, 0x84, 0xFF);
        var heading = Caption("\uE787", L.T("Напоминания"), accent);
        var (titleBox, titleInput) = Field(L.T("О чём напомнить?"));
        var (whenBox, whenInput) = Field(L.T("Когда: 18:30, завтра 9:00, через 20 мин"));
        titleBox.Margin = new Thickness(0, 8, 0, 6);
        whenBox.Margin = new Thickness(0, 0, 0, 6);
        var hint = W("", 11, null, Dim);
        hint.Margin = new Thickness(2, 0, 0, 8);

        var list = new StackPanel();
        string lastKey = "";
        var scroll = new ScrollViewer
        {
            Content = list,
            MaxHeight = 190,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        void AddReminder()
        {
            if (Settings.ReadOnly) return;
            var title = titleInput.Text.Trim();
            var when = CalendarService.ParseWhen(whenInput.Text);
            if (title.Length == 0 || when == null)
            {
                hint.Text = title.Length == 0
                    ? L.T("Напишите, о чём напомнить")
                    : L.T("Не понял время. Примеры: 18:30, завтра 9:00, через 20 мин");
                hint.Foreground = Brushes.OrangeRed;
                return;
            }

            _settings.Reminders.Add(new Reminder { Title = title, When = when.Value });
            _settings.Save();
            titleInput.Clear();
            whenInput.Clear();
            hint.Text = L.T("Напоминание добавлено") + " · " + when.Value.ToString("dd.MM HH:mm", Loc.Culture);
            hint.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Fg2");
            lastKey = "";
            Refresh();
        }

        var add = Pill(L.T("Добавить напоминание"), AddReminder, accent, double.NaN, 32);
        titleInput.IsEnabled = !Settings.ReadOnly;
        whenInput.IsEnabled = !Settings.ReadOnly;
        titleInput.KeyDown += (_, e) => { if (e.Key == Key.Enter) { AddReminder(); e.Handled = true; } };
        whenInput.KeyDown += (_, e) => { if (e.Key == Key.Enter) { AddReminder(); e.Handled = true; } };

        var content = new StackPanel();
        content.Children.Add(heading);
        content.Children.Add(titleBox);
        content.Children.Add(whenBox);
        content.Children.Add(add);
        content.Children.Add(hint);
        content.Children.Add(scroll);
        body.Children.Add(content);

        void Refresh()
        {
            var events = _calendar.Upcoming(30).Where(e => !e.IsReminder)
                .Concat(_settings.Reminders
                    .Where(r => r.When > DateTime.Now.AddMinutes(-30))
                    .Select(r => new CalendarService.Event(r.Title, r.When, false, true)))
                .OrderBy(e => e.Start)
                .ToList();
            var key = string.Join("|", events.Select(e => e.Title + e.Start.Ticks + e.IsReminder));
            if (key == lastKey) return;
            lastKey = key;
            list.Children.Clear();

            if (events.Count == 0)
            {
                list.Children.Add(W(L.T("Пока нет напоминаний"), 12.5, null, Dim));
                return;
            }

            foreach (var ev in events)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 7), LastChildFill = true };
                var when = W(ev.Start.ToString("dd.MM HH:mm", Loc.Culture), 11, null, Dim);
                when.MinWidth = 88;
                when.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(when, Dock.Left);
                row.Children.Add(when);

                if (ev.IsReminder)
                {
                    var remove = Pill("×", () =>
                    {
                        _settings.Reminders.RemoveAll(r => r.Title == ev.Title && r.When == ev.Start);
                        _settings.Save();
                        lastKey = "";
                        Refresh();
                    }, null, 28, 26);
                    DockPanel.SetDock(remove, Dock.Right);
                    row.Children.Add(remove);
                }

                var label = W((ev.IsReminder ? "🔔 " : "• ") + ev.Title, 12.5);
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(label);
                list.Children.Add(row);
            }
        }

        Refresh();
        return Refresh;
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
