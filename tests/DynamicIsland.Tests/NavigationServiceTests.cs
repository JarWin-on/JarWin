using JarWin.Navigation;

namespace DynamicIsland.Tests;

public sealed class NavigationServiceTests
{
    [Fact]
    public void NavigateTo_SetsCurrentViewModel()
    {
        NavigationService service = new();
        object viewModel = new();

        service.NavigateTo(viewModel);

        Assert.Same(viewModel, service.CurrentViewModel);
    }

    [Fact]
    public void NavigateTo_RaisesChangedEvent()
    {
        NavigationService service = new();
        int eventCount = 0;

        service.CurrentViewModelChanged += (_, _) => eventCount++;

        service.NavigateTo(new object());

        Assert.Equal(1, eventCount);
    }

    [Fact]
    public void NavigateTo_SameInstance_DoesNotRaiseChangedEventAgain()
    {
        NavigationService service = new();
        object viewModel = new();
        int eventCount = 0;

        service.CurrentViewModelChanged += (_, _) => eventCount++;

        service.NavigateTo(viewModel);
        service.NavigateTo(viewModel);

        Assert.Equal(1, eventCount);
    }
}