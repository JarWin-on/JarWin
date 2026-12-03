using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>Home tab: region capture, OCR and QR actions.</summary>
public partial class MainWindow
{
    // colour of each action's icon chip (iOS Control Centre style)
    private static readonly Dictionary<string, (string Top, string Bottom)> ActionColors = new()
    {
        ["region"] = ("#3A9BFF", "#0A6CE0"), ["ocr"] = ("#FFB340", "#F08A00"),
        ["qr"] = ("#4AE06F", "#22B348"),
    };

    private static Brush ChipBrush(string id)
    {
        var (top, bottom) = ActionColors.GetValueOrDefault(id, ("#3A9BFF", "#0A6CE0"));
        var b = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);
        b.Freeze();
        return b;
    }

    public static readonly (string Id, string Glyph, string Label)[] AllActions =
    [
        ("region", "", L.T("Область")),
        ("ocr", "", L.T("Текст с экрана")),
        ("qr", "", L.T("QR-код")),
    ];

    private bool _busy;

    private void InitHome() => BuildHome();

    // three big ones get a wide tile, the rest are round buttons - like Control Centre
    private static readonly HashSet<string> WideActions = ["region", "ocr"];

    private static Brush TintBrush(string hex, byte alpha = 0x2E)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static Brush TintText(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private void BuildHome()
    {
        ActionsGrid.Children.Clear();
        var chosen = AllActions.Where(a => _settings.Actions.Contains(a.Id)).ToList();
        var wide = chosen.Where(a => WideActions.Contains(a.Id)).ToList();
        var round = chosen.Where(a => !WideActions.Contains(a.Id)).ToList();
        double wideWidth = wide.Count == 0 ? 0 : Math.Floor((568 - 8.0 * wide.Count) / wide.Count);
        double roundWidth = round.Count == 0 ? 0 : Math.Floor(Math.Min(113, 566.0 / Math.Max(5, round.Count)));

        foreach (var (id, glyph, label) in wide.Concat(round))
        {
            var (top, _) = ActionColors.GetValueOrDefault(id, ("#3A9BFF", "#0A6CE0"));
            var b = new Button
            {
                Style = (Style)FindResource(WideActions.Contains(id) ? "WideAction" : "RoundAction"),
                Tag = glyph,
                Content = label,
                Width = WideActions.Contains(id) ? wideWidth : roundWidth,
            };
            if (WideActions.Contains(id)) b.Background = ChipBrush(id);
            else
            {
                b.Foreground = TintText(top);
                b.Background = TintBrush(top, 0x22);
            }
            b.Click += (_, _) => _ = RunAction(id);
            ActionsGrid.Children.Add(b);
        }

        bool actions = _settings.HomeActions && ActionsGrid.Children.Count > 0;
        ActionsGrid.Visibility = actions ? Visibility.Visible : Visibility.Collapsed;
        HomeMusic.Visibility = _settings.HomeMusic ? Visibility.Visible : Visibility.Collapsed;
        bool showHomeWeather = _settings.HomeWeather && !string.IsNullOrWhiteSpace(_settings.City);
        HomeWeather.Visibility = showHomeWeather ? Visibility.Visible : Visibility.Collapsed;
        HomeStrips.Visibility = _settings.HomeMusic || showHomeWeather ? Visibility.Visible : Visibility.Collapsed;
        HomeStrips.Margin = new Thickness(4, actions ? 6 : 0, 4, 0);
        HomeApps.Visibility = _settings.HomeApps ? Visibility.Visible : Visibility.Collapsed;

        // weather alone stretches over the whole row
        if (!_settings.HomeMusic)
        {
            Grid.SetColumn(HomeWeather, 0);
            Grid.SetColumnSpan(HomeWeather, 2);
            HomeWeather.Width = double.NaN;
            HomeWeather.Margin = new Thickness(0);
        }
        else
        {
            Grid.SetColumn(HomeWeather, 1);
            Grid.SetColumnSpan(HomeWeather, 1);
            HomeWeather.Width = 176;
            HomeWeather.Margin = new Thickness(8, 0, 0, 0);
        }

        if (!actions && !_settings.HomeMusic && !showHomeWeather)
        {
            // never leave Home empty
            HomeStrips.Visibility = Visibility.Visible;
            HomeMusic.Visibility = Visibility.Visible;
        }
        Remeasure();
    }

    public async Task RunAction(string id)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            switch (id)
            {
                case "region": await RegionScreenshotAsync(); break;
                case "ocr": await OcrFromScreenAsync(); break;
                case "qr": await QrFromScreenAsync(); break;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"action {id}: {ex}");
            ShowToast("", L.T("Не получилось"), ex.Message);
        }
        finally { _busy = false; }
    }

    /// <summary>Take a picture of the desktop without the island in it.</summary>
    private async Task<(BitmapSource Image, System.Drawing.Rectangle Bounds)> CaptureWithoutIslandAsync()
    {
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 0;
        await Task.Delay(160);
        try { return CaptureService.CaptureDesktop(); }
        finally { if (!_fullscreenHidden) Root.Opacity = 1; }
    }

    private async Task<BitmapSource?> PickRegionAsync()
    {
        var (desktop, _) = await CaptureWithoutIslandAsync();
        var picked = await RegionPicker.PickRegionAsync(desktop);
        return picked?.Image;
    }

    /// <summary>A full-screen program (a game) is in front: a snapshot must not open windows and take its focus.</summary>
    private bool FullscreenInFront => _hwnd != IntPtr.Zero && Native.IsFullscreenAppActive(_hwnd);

    private async Task RegionScreenshotAsync()
    {
        // Region selection cannot be shown over an exclusive full-screen game.
        if (FullscreenInFront)
        {
            ShowToast("", L.T("Выделение недоступно"), L.T("Сверните игру или переключите её в оконный режим."));
            return;
        }
        var img = await PickRegionAsync();
        if (img != null) ShotTaken(img);
    }

    private void ShotTaken(BitmapSource img, bool quick = false)
    {
        if (!quick && !_settings.ScreenshotQuick) { new ScreenshotEditor(img).Show(); return; }
        var path = CaptureService.SavePng(img);
        bool copied = false;
        try { Clipboard.SetImage(img); copied = true; }
        catch (Exception ex) { Log.Write("screenshot to clipboard: " + ex.Message); }   // another program holds the clipboard
        ShowToast("\uE722", copied ? L.T("Снимок сохранён и скопирован") : L.T("Снимок сохранён, но не скопирован: буфер обмена занят"),
            System.IO.Path.GetFileName(path), () => new ScreenshotEditor(img).Show());
        // the user's own choice, as after saving in the editor; never in a game (it would take the game's focus)
        if (_settings.ScreenshotReveal && !quick) CaptureService.Reveal(path);
    }


    private async Task OcrFromScreenAsync()
    {
        var img = await PickRegionAsync();
        if (img == null) return;
        var text = await CaptureService.RecognizeTextAsync(img);
        if (text.Length == 0)
        {
            ShowToast("", L.T("Текст не найден"), L.T("Попробуйте выделить крупнее"));
            return;
        }
        Clipboard.SetText(text);
        ShowToast("", "Текст скопирован", text.Replace(Environment.NewLine, " "), () =>
        {
            var editor = new ScreenshotEditor(img);
            editor.Show();
            _ = editor.RunOcrAsync();
        });
    }

    private async Task QrFromScreenAsync()
    {
        var img = await PickRegionAsync();
        if (img == null) return;
        var text = CaptureService.DecodeQr(img);
        if (text == null)
        {
            ShowToast("", L.T("QR-код не найден"), L.T("Выделите код целиком"));
            return;
        }
        Clipboard.SetText(text);
        bool link = Services.SafeShell.IsWebUrl(text);
        ShowToast("", link ? L.T("Ссылка из QR — нажмите, чтобы открыть") : L.T("QR-код скопирован"), text,
            link ? () => Services.SafeShell.OpenUrl(text) : null, ms: 4500);
    }


}
