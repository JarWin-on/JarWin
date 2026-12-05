using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>Full-screen overlay over a frozen screenshot: drag to select a region.</summary>
public sealed class RegionPicker : Window
{
    private readonly BitmapSource _desktop;
    private readonly double _scale; // physical px per DIP
    private readonly Canvas _canvas = new();
    private readonly Path _dim = new() { Fill = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), IsHitTestVisible = false };
    private readonly Rectangle _frame = new()
    {
        Stroke = Brushes.White, StrokeThickness = 2, RadiusX = 6, RadiusY = 6,
        IsHitTestVisible = false, Visibility = Visibility.Collapsed,
    };
    private readonly Border _label = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1C, 0x1C, 0x1E)),
        CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 4, 9, 4),
        IsHitTestVisible = false, Visibility = Visibility.Collapsed,
    };
    private readonly TextBlock _labelText = new() { Foreground = Brushes.White, FontSize = 12 };

    private Point? _start;
    private readonly TaskCompletionSource<object?> _result = new();

    private RegionPicker(BitmapSource desktop)
    {
        _desktop = desktop;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        _scale = desktop.PixelWidth / Width;

        var image = new Image { Source = desktop, Width = Width, Height = Height, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        _canvas.Children.Add(image);
        _canvas.Children.Add(_dim);
        _canvas.Children.Add(_frame);
        _label.Child = _labelText;
        _canvas.Children.Add(_label);

        UpdateDim(Rect.Empty);

        Content = _canvas;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Finish(null); };
        MouseRightButtonUp += (_, _) => Finish(null);
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        Loaded += (_, _) => { Activate(); Focus(); };
        Closed += (_, _) => _result.TrySetResult(null);
    }

    public static async Task<(BitmapSource Image, Int32Rect Rect)?> PickRegionAsync(BitmapSource desktop)
    {
        var w = new RegionPicker(desktop);
        w.Show();
        return await w._result.Task as (BitmapSource, Int32Rect)?;
    }

    private void UpdateDim(Rect hole)
    {
        Geometry full = new RectangleGeometry(new Rect(0, 0, Width, Height));
        _dim.Data = hole.IsEmpty
            ? full
            : new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(hole, 6, 6));
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _start = e.GetPosition(_canvas);
        CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(_canvas);

        if (_start is not Point s) return;
        var r = new Rect(s, p);
        _frame.Visibility = Visibility.Visible;
        _frame.Width = r.Width;
        _frame.Height = r.Height;
        Canvas.SetLeft(_frame, r.X);
        Canvas.SetTop(_frame, r.Y);
        UpdateDim(r);

        _labelText.Text = $"{Math.Round(r.Width * _scale)} × {Math.Round(r.Height * _scale)}";
        _label.Visibility = Visibility.Visible;
        Canvas.SetLeft(_label, r.X);
        Canvas.SetTop(_label, Math.Max(0, r.Y - 30));
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_start is not Point s) return;
        ReleaseMouseCapture();
        var r = new Rect(s, e.GetPosition(_canvas));
        if (r.Width < 4 || r.Height < 4)
        {
            Finish(null);
            return;
        }

        var px = new Int32Rect(
            (int)Math.Round(r.X * _scale), (int)Math.Round(r.Y * _scale),
            (int)Math.Round(r.Width * _scale), (int)Math.Round(r.Height * _scale));
        px.Width = Math.Min(px.Width, _desktop.PixelWidth - px.X);
        px.Height = Math.Min(px.Height, _desktop.PixelHeight - px.Y);
        Finish((CaptureService.Crop(_desktop, px), px));
    }

    private void Finish(object? value)
    {
        _result.TrySetResult(value);
        Close();
    }
}
