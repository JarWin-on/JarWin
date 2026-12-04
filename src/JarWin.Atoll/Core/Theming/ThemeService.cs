
using System;
using System.Windows;
using System.Windows.Media;
using JarWin.Configuration;

namespace JarWin.Theming;

public sealed class ThemeService
{
    public void Apply(AppearanceSettings appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);

        Application application = Application.Current
            ?? throw new InvalidOperationException(
                "Приложение WPF ещё не инициализировано.");

        if (!TryParseColor(appearance.BackgroundColor, out Color background))
            throw new ArgumentException(
                $"Некорректный основной цвет: {appearance.BackgroundColor}");

        if (!TryParseColor(appearance.SecondaryBackgroundColor, out Color surface))
            throw new ArgumentException(
                $"Некорректный дополнительный цвет: {appearance.SecondaryBackgroundColor}");

        if (!TryParseColor(appearance.TextColor, out Color text))
            throw new ArgumentException(
                $"Некорректный цвет текста: {appearance.TextColor}");

        application.Resources["Color.Background"] = background;
        application.Resources["Color.Surface"] = surface;
        application.Resources["Color.TextPrimary"] = text;

        application.Resources["Brush.Background"] =
            new SolidColorBrush(background);

        application.Resources["Brush.Surface"] =
            new SolidColorBrush(surface);

        application.Resources["Brush.TextPrimary"] =
            new SolidColorBrush(text);
    }

    public static bool TryParseColor(string? value, out Color color)
    {
        color = Colors.Transparent;

        if (string.IsNullOrWhiteSpace(value))
            return false;

        try
        {
            object? converted = ColorConverter.ConvertFromString(value);

            if (converted is not Color parsedColor)
                return false;

            color = parsedColor;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }
}
