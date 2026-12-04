using System.Windows;
using System.Windows.Media;
using JarWin.Configuration;

namespace JarWin.Theming;

public sealed class ThemeService
{
    public void Apply(AppearanceSettings appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        var application = Application.Current
            ?? throw new InvalidOperationException("The WPF application has not been initialized.");

        if (!TryParseColor(appearance.BackgroundColor, out var background))
            throw new ArgumentException($"Invalid background color: {appearance.BackgroundColor}");
        if (!TryParseColor(appearance.SecondaryBackgroundColor, out var surface))
            throw new ArgumentException($"Invalid surface color: {appearance.SecondaryBackgroundColor}");
        if (!TryParseColor(appearance.TextColor, out var text))
            throw new ArgumentException($"Invalid text color: {appearance.TextColor}");

        application.Resources["Color.Background"] = background;
        application.Resources["Color.Surface"] = surface;
        application.Resources["Color.TextPrimary"] = text;
        application.Resources["Brush.Background"] = new SolidColorBrush(background);
        application.Resources["Brush.Surface"] = new SolidColorBrush(surface);
        application.Resources["Brush.TextPrimary"] = new SolidColorBrush(text);
    }

    public static bool TryParseColor(string? value, out Color color)
    {
        color = Colors.Transparent;
        if (string.IsNullOrWhiteSpace(value)) return false;
        try
        {
            var converted = ColorConverter.ConvertFromString(value);
            if (converted is not Color parsed) return false;
            color = parsed;
            return true;
        }
        catch (FormatException) { return false; }
        catch (NotSupportedException) { return false; }
    }
}
