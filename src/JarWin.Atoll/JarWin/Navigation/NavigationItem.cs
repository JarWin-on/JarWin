using CommunityToolkit.Mvvm.ComponentModel;

namespace JarWin.Navigation;

public sealed partial class NavigationItem(string title, string description, string glyph, bool isImplemented = false)
    : ObservableObject
{
    public string Title { get; } = title;
    public string Description { get; } = description;
    public string Glyph { get; } = glyph;
    public bool IsImplemented { get; } = isImplemented;

    [ObservableProperty]
    private bool isSelected;
}
