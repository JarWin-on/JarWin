namespace JarWin.Navigation;

public sealed class NavigationService : INavigationService
{
    public object? CurrentViewModel { get; private set; }

    public event EventHandler? CurrentViewModelChanged;

    public void NavigateTo(object viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        if (ReferenceEquals(CurrentViewModel, viewModel))
            return;

        CurrentViewModel = viewModel;
        CurrentViewModelChanged?.Invoke(this, EventArgs.Empty);
    }
}
