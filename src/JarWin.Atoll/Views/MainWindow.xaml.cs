using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using JarWin.Atoll.Animation;
using JarWin.Atoll.Core;

namespace JarWin.Atoll.Views;

/// <summary>
/// Atoll-inspired shell: a fixed transparent host window and a spring-animated island inside it.
/// Feature modules are intentionally kept out of this starter shell.
/// </summary>
public partial class MainWindow : Window
{
    private readonly SpringAnimator _widthAnimator = new(200) { Stiffness = 340, Damping = 31 };
    private readonly SpringAnimator _heightAnimator = new(36) { Stiffness = 340, Damping = 31 };
    private readonly SpringAnimator _contentOpacityAnimator = new(0) { Stiffness = 300, Damping = 28 };
    private IslandState _state = IslandState.Compact;

    public MainWindow()
    {
        InitializeComponent();

        _widthAnimator.Updated += value => Island.Width = value;
        _heightAnimator.Updated += value => Island.Height = value;
        _contentOpacityAnimator.Updated += value => ExpandedContent.Opacity = value;
        _contentOpacityAnimator.Completed += () =>
        {
            if (_state == IslandState.Compact)
            {
                ExpandedContent.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Visible;
            }
        };

        Loaded += (_, _) =>
        {
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 0;
            UpdateIslandShape();
        };

        PreviewKeyDown += MainWindow_PreviewKeyDown;
    }

    private void ExpandButton_Click(object sender, RoutedEventArgs e) => Expand();

    private void CollapseButton_Click(object sender, RoutedEventArgs e) => Collapse();

    private void Expand()
    {
        if (_state == IslandState.Expanded) return;
        _state = IslandState.Expanded;

        ExpandedContent.Visibility = Visibility.Visible;
        ExpandedContent.IsHitTestVisible = true;
        CompactView.Visibility = Visibility.Collapsed;

        _widthAnimator.AnimateTo(620);
        _heightAnimator.AnimateTo(360);
        _contentOpacityAnimator.AnimateTo(1);

        IslandScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.015, TimeSpan.FromMilliseconds(180)) { AutoReverse = true });
    }

    private void Collapse()
    {
        if (_state == IslandState.Compact) return;
        _state = IslandState.Compact;

        _contentOpacityAnimator.AnimateTo(0);
        _widthAnimator.AnimateTo(200);
        _heightAnimator.AnimateTo(36);

        ExpandedContent.IsHitTestVisible = false;
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _state == IslandState.Expanded)
        {
            Collapse();
            e.Handled = true;
        }
    }

    private void Island_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateIslandShape();

    private void UpdateIslandShape()
    {
        double width = Island.ActualWidth;
        double height = Island.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double radius = Math.Min(18, height / 2);
        IslandShape.Data = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
    }

    private void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        // Kept as a hook for Atoll-style hover/reach interactions.
    }

    private void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        // The shell does not auto-collapse on hover; Escape or the fold button controls its state.
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
