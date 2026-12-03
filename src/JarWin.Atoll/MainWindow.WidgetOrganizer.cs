using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

public partial class MainWindow
{
    /// <summary>One continuous organizer surface: tasks, notes, timer and stopwatch.</summary>
    private Action OrganizerWidget(Grid body)
    {
        var stack = new StackPanel();
        var pageMode = Window.GetWindow(body) is not DesktopWidgetWindow;
        var scroll = new ScrollViewer
        {
            Content = stack,
            MaxHeight = 540,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false
        };
        body.Children.Add(scroll);

        var sections = new Dictionary<string, (string Title, Func<Grid, Action> Build, double Height)>
        {
            ["tasks"] = (L.T("Задачи"), page => TodoWidget(page, compact: false), 120),
            ["notes"] = (L.T("Заметки"), NotesWidget, 150),
            ["timer"] = (L.T("Таймер"), OrganizerTimerWidget, 110),
            ["stopwatch"] = (L.T("Секундомер"), page => StopwatchWidget(page, big: true), 120),
        };
        var updates = new List<Action>();

        List<string> OrderedSections()
        {
            var order = _settings.OrganizerSectionOrder.Where(sections.ContainsKey).Distinct().ToList();
            order.AddRange(sections.Keys.Where(id => !order.Contains(id)));
            return order.OrderBy(id => _settings.OrganizerPinnedSections.Contains(id) ? 0 : 1).ToList();
        }

        void MoveSection(string moving, string target)
        {
            if (moving == target) return;
            var order = OrderedSections();
            int from = order.IndexOf(moving), to = order.IndexOf(target);
            if (from < 0 || to < 0) return;
            order.RemoveAt(from);
            if (to > from) to--;
            order.Insert(Math.Clamp(to, 0, order.Count), moving);
            _settings.OrganizerSectionOrder = order;
            _settings.Save();
            RenderOrganizerPage(rebuild: true);
        }

        void Section(string id, (string Title, Func<Grid, Action> Build, double Height) definition)
        {
            var panel = new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10),
                AllowDrop = pageMode
            };
            panel.SetResourceReference(Border.BackgroundProperty, "WFill");
            var root = new StackPanel();
            var content = new Grid { MinHeight = definition.Height };
            if (pageMode)
            {
                bool pinned = _settings.OrganizerPinnedSections.Contains(id);
                var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = true };
                var actions = new StackPanel { Orientation = Orientation.Horizontal };
                if (id is "timer" or "stopwatch")
                {
                    var desktopId = id == "timer" ? OrganizerTimerWidgetId : OrganizerStopwatchWidgetId;
                    var desktopPin = Pill(IsOrganizerItemPinned(desktopId) ? L.T("Убрать с экрана") : L.T("На рабочий стол"), () =>
                    {
                        ToggleOrganizerDesktopItem(desktopId);
                        RenderOrganizerPage(rebuild: true);
                    }, null, double.NaN, 26);
                    desktopPin.Margin = new Thickness(0, 0, 6, 0);
                    actions.Children.Add(desktopPin);
                }
                var pin = Pill(pinned ? L.T("Открепить") : L.T("Закрепить"), () =>
                {
                    if (pinned) _settings.OrganizerPinnedSections.Remove(id);
                    else _settings.OrganizerPinnedSections.Add(id);
                    _settings.Save();
                    RenderOrganizerPage(rebuild: true);
                }, null, double.NaN, 26);
                var hide = Pill(L.T("Убрать"), () =>
                {
                    if (_settings.OrganizerPinnedSections.Contains(id)) return;
                    if (!_settings.OrganizerHiddenSections.Contains(id)) _settings.OrganizerHiddenSections.Add(id);
                    _settings.Save();
                    RenderOrganizerPage(rebuild: true);
                }, null, double.NaN, 26);
                pin.Margin = new Thickness(0, 0, 6, 0);
                hide.IsEnabled = !pinned;
                actions.Children.Add(pin);
                actions.Children.Add(hide);
                DockPanel.SetDock(actions, Dock.Right);
                header.Children.Add(actions);

                var handle = W("⠿", 16, FontWeights.SemiBold, Dim);
                handle.Cursor = Cursors.SizeAll;
                handle.VerticalAlignment = VerticalAlignment.Center;
                handle.Margin = new Thickness(0, 0, 8, 0);
                var label = W(definition.Title, 12.5, FontWeights.SemiBold, Dim);
                label.VerticalAlignment = VerticalAlignment.Center;
                header.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { handle, label } });

                Point dragStart = default;
                handle.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(handle);
                handle.PreviewMouseMove += (_, e) =>
                {
                    if (e.LeftButton != MouseButtonState.Pressed) return;
                    var point = e.GetPosition(handle);
                    if (Math.Abs(point.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                        Math.Abs(point.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                    DragDrop.DoDragDrop(handle, id, DragDropEffects.Move);
                };
                panel.DragOver += (_, e) =>
                {
                    e.Effects = e.Data.GetDataPresent(typeof(string)) ? DragDropEffects.Move : DragDropEffects.None;
                    e.Handled = true;
                };
                panel.Drop += (_, e) =>
                {
                    if (e.Data.GetData(typeof(string)) is string moving && sections.ContainsKey(moving))
                        MoveSection(moving, id);
                    e.Handled = true;
                };
                root.Children.Add(header);
            }
            root.Children.Add(content);
            panel.Child = root;
            stack.Children.Add(panel);
            updates.Add(definition.Build(content));
        }

        void BuildSections()
        {
            stack.Children.Clear();
            updates.Clear();

            if (pageMode)
            {
                var hidden = _settings.OrganizerHiddenSections.Where(sections.ContainsKey).Distinct().ToList();
                if (hidden.Count > 0)
                {
                    var restore = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                    restore.Children.Add(W(L.T("Добавить раздел:"), 12, FontWeights.SemiBold, Dim));
                    foreach (var id in hidden)
                    {
                        var sectionId = id;
                        var add = Pill(sections[id].Title, () =>
                        {
                            _settings.OrganizerHiddenSections.Remove(sectionId);
                            _settings.Save();
                            RenderOrganizerPage(rebuild: true);
                        }, null, double.NaN, 28);
                        add.Margin = new Thickness(6, 0, 0, 4);
                        restore.Children.Add(add);
                    }
                    stack.Children.Add(restore);
                }
            }

            foreach (var id in OrderedSections())
            {
                if (_settings.OrganizerHiddenSections.Contains(id)) continue;
                Section(id, sections[id]);
            }
        }

        BuildSections();
        return () =>
        {
            foreach (var update in updates)
                update();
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
