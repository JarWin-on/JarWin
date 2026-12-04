using CommunityToolkit.Mvvm.ComponentModel;

namespace JarWin.Navigation;

public sealed partial class NavigationItem : ObservableObject
{
    public NavigationItem(string title, string description, string glyph, bool isImplemented = false)
    {
        Title = title;
        Description = description;
        Glyph = glyph;
        IsImplemented = isImplemented;
    }

    public string Title { get; }
    public string Description { get; }
    public string Glyph { get; }
    public bool IsImplemented { get; }

    [ObservableProperty]
    private bool isSelected;
}
