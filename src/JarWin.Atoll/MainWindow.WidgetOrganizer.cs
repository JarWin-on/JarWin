using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using DynamicIsland.Services;

namespace DynamicIsland;

public partial class MainWindow
{
    /// <summary>One home for personal organization: tasks, reminders, notes, a timer and a stopwatch.</summary>
    private Action OrganizerWidget(Grid body)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        var heading = W(L.T("Организатор"), 15, FontWeights.SemiBold);
        heading.Margin = new Thickness(0, 0, 0, 8);
        root.Children.Add(heading);

        var tabs = new TabControl { Margin = new Thickness(0, 2, 0, 0), Background = Brushes.Transparent };
        Grid.SetRow(tabs, 1);
        root.Children.Add(tabs);
        body.Children.Add(root);

        var updates = new List<Action>();
        void Add(string title, Func<Grid, Action> build)
        {
            var page = new Grid { Margin = new Thickness(8, 8, 8, 4) };
            updates.Add(build(page));
            tabs.Items.Add(new TabItem { Header = L.T(title), Content = page });
        }

        Add("Задачи", page => TodoWidget(page, compact: false));
        Add("Напоминания", OrganizerRemindersWidget);
        Add("Заметки", NotesWidget);
        Add("Таймер", TimerTab);
        Add("Секундомер", page => StopwatchWidget(page, big: true));

        // Keep every section's live view current, including running timers when another tab is open.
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
}
