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
    private const string OrganizerTimerWidgetId = "organizer-timer";
    private const string OrganizerStopwatchWidgetId = "organizer-stopwatch";

    private static bool IsOrganizerDesktopItem(string id) =>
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

    // Legacy standalone note, timer and stopwatch cards are retired. InitWidgets removes saved instances.
    private WidgetKind? OrganizerDesktopWidgetKind(string id) => null;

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
