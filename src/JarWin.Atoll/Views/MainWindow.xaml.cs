using System.Windows;
using JarWin.Atoll.Animation;
using JarWin.Atoll.Core;

namespace JarWin.Atoll.Views;

public partial class MainWindow : Window
{
    private readonly SpringAnimator _widthAnimator = new(430);
    private readonly SpringAnimator _heightAnimator = new(78);
    private readonly SpringAnimator _contentOpacityAnimator = new(0);
    private IslandState _state = IslandState.Compact;

    public MainWindow()
    {
        InitializeComponent();

        _widthAnimator.Updated += value => Width = value;
        _heightAnimator.Updated += value => Height = value;
        _contentOpacityAnimator.Updated += value => ExpandedContent.Opacity = value;

        Loaded += (_, _) =>
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Left + (workArea.Width - Width) / 2;
            Top = workArea.Top + 18;
        };
    }

    private void ExpandButton_Click(object sender, RoutedEventArgs e)
    {
        if (_state == IslandState.Compact)
            Expand();
        else
            Collapse();
    }

    private void Expand()
    {
        _state = IslandState.Expanded;
        ExpandButton.Content = "Свернуть";
        ExpandedContent.IsHitTestVisible = true;
        _widthAnimator.AnimateTo(650);
        _heightAnimator.AnimateTo(260);
        _contentOpacityAnimator.AnimateTo(1);
    }

    private void Collapse()
    {
        _state = IslandState.Compact;
        ExpandButton.Content = "Открыть";
        _contentOpacityAnimator.AnimateTo(0);
        _widthAnimator.AnimateTo(430);
        _heightAnimator.AnimateTo(78);
        ExpandedContent.IsHitTestVisible = false;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
