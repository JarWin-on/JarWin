using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland;

public partial class MainWindow
{
    /// <summary>One home for personal organization: tasks, reminders, notes and time tools.</summary>
    private Action OrganizerWidget(Grid body)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        var heading = W(L.T("Организатор"), 15, FontWeights.SemiBold);
        heading.Margin = new Thickness(0, 0, 0, 8);
        root.Children.Add(heading);

        var tabs = new TabControl { Margin = new Thickness(0, 2, 0, 0), Background = System.Windows.Media.Brushes.Transparent };
        Grid.SetRow(tabs, 1);
        root.Children.Add(tabs);
        body.Children.Add(root);

        var updates = new List<Action>();
        void Add(string title, Func<Grid, Action> build)
        {
            var page = new Grid { Margin = new Thickness(8, 8, 8, 4) };
            var tick = build(page);
            updates.Add(tick);
            tabs.Items.Add(new TabItem { Header = L.T(title), Content = page });
        }

        Add("Задачи", page => TodoWidget(page, compact: false));
        Add("Напоминания", RemindersWidget);
        Add("Заметки", NotesWidget);
        Add("Таймер", page =>
        {
            var inner = new TabControl();
            var timerPage = new Grid { Margin = new Thickness(8) };
            var countdownPage = new Grid { Margin = new Thickness(8) };
            var timerTick = TimerTab(timerPage);
            var countdownTick = CountdownEditor(countdownPage, new Border());
            inner.Items.Add(new TabItem { Header = L.T("Обычный таймер"), Content = timerPage });
            inner.Items.Add(new TabItem { Header = L.T("До события"), Content = countdownPage });
            page.Children.Add(inner);
            return () => { timerTick(); countdownTick(); };
        });
        Add("Секундомер", page => StopwatchWidget(page, big: true));

        return () =>
        {
            if (tabs.SelectedContent is Grid selected)
            {
                int index = tabs.SelectedIndex;
                if (index >= 0 && index < updates.Count) updates[index]();
            }
        };
    }
}
