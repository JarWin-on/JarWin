using System.Windows;
using System.Windows.Controls;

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

        var tabs = new TabControl { Margin = new Thickness(0, 2, 0, 0), Background = System.Windows.Media.Brushes.Transparent };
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
        Add("Напоминания", RemindersWidget);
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
}
