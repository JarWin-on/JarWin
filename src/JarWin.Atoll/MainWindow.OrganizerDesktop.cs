using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

public partial class MainWindow
{
    private static string OrganizerTaskWidgetId(Guid id) => "organizer-task:" + id.ToString("N");
    private static string OrganizerNoteWidgetId(Guid id) => "organizer-note:" + id.ToString("N");
    private const string OrganizerTimerWidgetId = "organizer-timer";
    private const string OrganizerStopwatchWidgetId = "organizer-stopwatch";

    private static bool IsOrganizerDesktopItem(string id) =>
        id.StartsWith("organizer-task:", StringComparison.Ordinal) ||
        id.StartsWith("organizer-note:", StringComparison.Ordinal) ||
        id == OrganizerTimerWidgetId || id == OrganizerStopwatchWidgetId;

    private bool IsOrganizerItemPinned(string id) => _settings.DesktopWidgets.Contains(id);

    private void ToggleOrganizerDesktopItem(string id)
    {
        if (Settings.ReadOnly) return;
        if (_settings.DesktopWidgets.Contains(id))
        {
            RemoveWidget(id, undo: false);
            return;
        }

        if (_settings.WidgetsHidden) SetWidgetsHidden(false);
        if (!_settings.DesktopWidgets.Contains(id)) _settings.DesktopWidgets.Add(id);
        ShowWidget(id);
        _settings.Save();
        _widgetTimer.Start();
        if (_widgets.TryGetValue(id, out var window)) Materialize(window);
    }

    private WidgetKind? OrganizerDesktopWidgetKind(string id)
    {
        if (id.StartsWith("organizer-task:", StringComparison.Ordinal) &&
            Guid.TryParseExact(id["organizer-task:".Length..], "N", out var taskId))
        {
            var task = _settings.WidgetTodos.FirstOrDefault(x => x.Id == taskId);
            return task == null ? null : new WidgetKind(id, task.Text, L.T("Задача"), WidgetSize.Medium, GDo, "", Expands: false);
        }
        if (id.StartsWith("organizer-note:", StringComparison.Ordinal) &&
            Guid.TryParseExact(id["organizer-note:".Length..], "N", out var noteId))
        {
            var note = NotesStore.Notes.FirstOrDefault(x => x.Id == noteId);
            return note == null ? null : new WidgetKind(id, StickyNote.Title(note.Text, 36), L.T("Заметка"), WidgetSize.Medium, GDo, "", Expands: false);
        }
        return id switch
        {
            OrganizerTimerWidgetId => new WidgetKind(id, L.T("Таймер"), L.T("Отдельное окно таймера"), WidgetSize.Medium, GDo, "", Expands: false),
            OrganizerStopwatchWidgetId => new WidgetKind(id, L.T("Секундомер"), L.T("Отдельное окно секундомера"), WidgetSize.Large, GDo, "", Expands: false),
            _ => null
        };
    }

    private Action OrganizerDesktopItemWidget(string id, Grid body)
    {
        var root = new StackPanel();
        body.Children.Add(root);
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var title = W(L.T("Организатор"), 12.5, FontWeights.SemiBold, Dim);
        DockPanel.SetDock(title, Dock.Left);
        header.Children.Add(title);
        var unpin = Pill(L.T("Открепить"), () => RemoveWidget(id, undo: false), null, double.NaN, 26);
        DockPanel.SetDock(unpin, Dock.Right);
        header.Children.Add(unpin);
        root.Children.Add(header);

        if (id.StartsWith("organizer-task:", StringComparison.Ordinal) &&
            Guid.TryParseExact(id["organizer-task:".Length..], "N", out var taskId))
        {
            var task = _settings.WidgetTodos.FirstOrDefault(x => x.Id == taskId);
            if (task == null) return () => RemoveWidget(id, undo: false);
            title.Text = L.T("Задача");
            var text = W(task.Text, 17, FontWeights.SemiBold);
            text.TextWrapping = TextWrapping.Wrap;
            text.Margin = new Thickness(0, 4, 0, 14);
            root.Children.Add(text);
            root.Children.Add(Pill(L.T("Выполнено"), () =>
            {
                _settings.WidgetTodos.Remove(task);
                _settings.Save();
                RemoveWidget(id, undo: false);
                TickWidgets();
            }, Acc(0x30, 0xD1, 0x58), 120, 32));
            return () => { if (!_settings.WidgetTodos.Contains(task)) RemoveWidget(id, undo: false); };
        }

        if (id.StartsWith("organizer-note:", StringComparison.Ordinal) &&
            Guid.TryParseExact(id["organizer-note:".Length..], "N", out var noteId))
        {
            var note = NotesStore.Notes.FirstOrDefault(x => x.Id == noteId);
            if (note == null) return () => RemoveWidget(id, undo: false);
            title.Text = L.T("Заметка");
            var box = new TextBox
            {
                Text = note.Text,
                MinHeight = 90,
                MaxHeight = 260,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 14,
                Padding = new Thickness(0),
            };
            var save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            void Commit()
            {
                save.Stop();
                note.Text = box.Text;
                NotesStore.Save();
            }
            save.Tick += (_, _) => Commit();
            box.TextChanged += (_, _) => { save.Stop(); save.Start(); };
            box.PreviewMouseLeftButtonDown += (_, _) =>
            {
                if (Window.GetWindow(body) is DesktopWidgetWindow host)
                {
                    host.Raised = true;
                    Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); }, DispatcherPriority.Input);
                }
            };
            body.Loaded += (_, _) =>
            {
                if (Window.GetWindow(body) is DesktopWidgetWindow host)
                {
                    host.Deactivated += (_, _) => host.Raised = false;
                    host.Closed += (_, _) => { if (save.IsEnabled) Commit(); };
                }
            };
            root.Children.Add(box);
            root.Children.Add(Pill(L.T("Удалить заметку"), () =>
            {
                Commit();
                NotesStore.Notes.Remove(note);
                NotesStore.Save();
                RemoveWidget(id, undo: false);
                TickWidgets();
            }, null, 130, 30));
            return () =>
            {
                if (!NotesStore.Notes.Contains(note)) { RemoveWidget(id, undo: false); return; }
                if (save.IsEnabled) Commit();
            };
        }

        if (id == OrganizerTimerWidgetId)
        {
            title.Text = L.T("Таймер");
            var timerContent = new Grid();
            root.Children.Add(timerContent);
            return OrganizerTimerWidget(timerContent);
        }
        if (id == OrganizerStopwatchWidgetId)
        {
            title.Text = L.T("Секундомер");
            var stopwatchContent = new Grid();
            root.Children.Add(stopwatchContent);
            return StopwatchWidget(stopwatchContent, big: true);
        }
        return () => { };
    }
}
