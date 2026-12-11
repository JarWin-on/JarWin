using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

public partial class ScreenshotEditor : Window
{
    private readonly BitmapSource _image;
    private readonly Stack<Action> _undo = new();
    private bool _textMode;
    private bool _loadingTextProperties;
    private readonly List<System.Windows.Controls.Primitives.Thumb> _resizeHandles = new();
    private TextBox? _selectedTextBox;
    private TextBox? _dragTextBox;
    private Point _dragStartPoint;
    private double _dragStartLeft, _dragStartTop;
    private TextAlignment _textAlignment = TextAlignment.Left;
    private Color _color = Color.FromRgb(0xFF, 0x45, 0x3A);
    private bool _marker;
    private string? _ocrText;
    private string? _link;

    public ScreenshotEditor(BitmapSource image)
    {
        InitializeComponent();
        Loc.TranslateTree(this);
        _image = image;

        Picture.Source = image;
        Surface.Width = Picture.Width = Ink.Width = image.PixelWidth;
        Surface.Height = Picture.Height = Ink.Height = image.PixelHeight;

        // fit the picture into ~80% of the screen
        var work = SystemParameters.WorkArea;
        double dpi = VisualTreeHelper.GetDpi(Application.Current.MainWindow!).DpiScaleX;
        double w = image.PixelWidth / dpi, h = image.PixelHeight / dpi;
        double k = Math.Min(1, Math.Min(work.Width * 0.8 / w, (work.Height * 0.8 - 120) / h));
        // the toolbar needs ~640 px; small crops are centred inside
        CanvasHost.Width = Math.Max(640, w * k);
        CanvasHost.Height = Math.Max(160, h * k);
        Zoom.MaxWidth = w * Math.Max(k, 1);
        Zoom.MaxHeight = h * Math.Max(k, 1);

        Ink.StrokeCollected += (_, e) =>
        {
            var stroke = e.Stroke;
            _undo.Push(() => Ink.Strokes.Remove(stroke));
        };
        ApplyPen();

        KeyDown += OnKeyDown;
        Loaded += (_, _) => Activate();
    }

    private double PixelsPerScreenUnit => _image.PixelWidth / Math.Max(1, CanvasHost.Width);

    private void ApplyPen()
    {
        Ink.EditingMode = InkCanvasEditingMode.Ink;
        double size = (_marker ? 18 : 4) * PixelsPerScreenUnit;
        Ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = _marker ? Color.FromArgb(0x70, _color.R, _color.G, _color.B) : _color,
            Width = size,
            Height = size,
            FitToCurve = true,
            IsHighlighter = _marker,
            StylusTip = _marker ? StylusTip.Rectangle : StylusTip.Ellipse,
        };
        PenButton.Opacity = _marker ? 0.5 : 1;
        MarkerButton.Opacity = _marker ? 1 : 0.5;
        EraserButton.Opacity = 0.5;
        TextLayer.IsHitTestVisible = false;
        TextFormattingToolbar.Visibility = Visibility.Collapsed;
        TextButton.Opacity = 0.5;
        Ink.Cursor = Cursors.Pen;
    }

    private void Color_Click(object sender, RoutedEventArgs e)
    {
        _color = (Color)ColorConverter.ConvertFromString((string)((Button)sender).Tag);
        if (_selectedTextBox != null)
        {
            _selectedTextBox.Foreground = new SolidColorBrush(_color);
            _selectedTextBox.CaretBrush = new SolidColorBrush(_color);
        }
        else if (!_textMode) ApplyPen();
    }

    private void Pen_Click(object sender, RoutedEventArgs e) { _selectedTextBox = null; UpdateSelectionAdorner(); _textMode = false; _marker = false; ApplyPen(); }
    private void Marker_Click(object sender, RoutedEventArgs e) { _selectedTextBox = null; UpdateSelectionAdorner(); _textMode = false; _marker = true; ApplyPen(); }

    private void Text_Click(object sender, RoutedEventArgs e)
    {
        _textMode = !_textMode;
        if (_textMode)
        {
            Ink.EditingMode = InkCanvasEditingMode.None;
            TextLayer.IsHitTestVisible = true;
            TextButton.Opacity = 1;
            PenButton.Opacity = MarkerButton.Opacity = EraserButton.Opacity = 0.5;
            Ink.Cursor = Cursors.IBeam;
        }
        else ApplyPen();
    }

    private void TextLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_textMode) return;
        var point = e.GetPosition(TextLayer);
        // TextBox renders its text through internal visual children, so OriginalSource
        // is usually not the TextBox itself. Resolve the owning TextBox instead.
        if (FindAncestorTextBox(e.OriginalSource as DependencyObject) is TextBox existing)
        {
            SelectTextBox(existing);
            return;
        }

        double scale = PixelsPerScreenUnit;
        var box = new TextBox
        {
            Width = 420 * scale,
            Height = 90 * scale,
            FontSize = 30 * scale,
            FontFamily = new FontFamily("Segoe UI"),
            Foreground = new SolidColorBrush(_color),
            CaretBrush = new SolidColorBrush(_color),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(5 * scale),
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalContentAlignment = VerticalAlignment.Top,
            TextAlignment = TextAlignment.Left
        };
        Canvas.SetLeft(box, Math.Clamp(point.X, 0, Math.Max(0, Surface.Width - box.Width)));
        Canvas.SetTop(box, Math.Clamp(point.Y, 0, Math.Max(0, Surface.Height - box.Height)));
        box.PreviewMouseLeftButtonDown += TextBox_PreviewMouseLeftButtonDown;
        box.PreviewMouseMove += TextBox_PreviewMouseMove;
        box.PreviewMouseLeftButtonUp += TextBox_PreviewMouseLeftButtonUp;
        TextLayer.Children.Add(box);
        _undo.Push(() => { TextLayer.Children.Remove(box); if (_selectedTextBox == box) { _selectedTextBox = null; UpdateSelectionAdorner(); } });
        SelectTextBox(box);
        box.Focus();
        Keyboard.Focus(box);
        e.Handled = true;
    }

    private static TextBox? FindAncestorTextBox(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is TextBox textBox) return textBox;
            source = VisualTreeHelper.GetParent(source);
        }
        return null;
    }

    private void UpdateSelectionAdorner()
    {
        SelectionLayer.Children.Clear();
        _resizeHandles.Clear();
        if (_selectedTextBox == null)
        {
            TextFormattingToolbar.Visibility = Visibility.Collapsed;
            return;
        }

        TextFormattingToolbar.Visibility = Visibility.Visible;
        var outline = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)),
            BorderThickness = new Thickness(Math.Max(1, PixelsPerScreenUnit)),
            Background = Brushes.Transparent,
            IsHitTestVisible = false
        };
        SelectionLayer.Children.Add(outline);

        string[] directions = { "NW", "N", "NE", "E", "SE", "S", "SW", "W" };
        foreach (string direction in directions)
        {
            var handle = new System.Windows.Controls.Primitives.Thumb
            {
                Width = 10 * PixelsPerScreenUnit,
                Height = 10 * PixelsPerScreenUnit,
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)),
                BorderThickness = new Thickness(Math.Max(1, PixelsPerScreenUnit)),
                Tag = direction,
                Cursor = direction switch
                {
                    "N" or "S" => Cursors.SizeNS,
                    "E" or "W" => Cursors.SizeWE,
                    "NW" or "SE" => Cursors.SizeNWSE,
                    _ => Cursors.SizeNESW
                }
            };
            handle.DragDelta += ResizeHandle_DragDelta;
            _resizeHandles.Add(handle);
            SelectionLayer.Children.Add(handle);
        }
        PositionSelectionAdorner();
    }

    private void PositionSelectionAdorner()
    {
        if (_selectedTextBox == null || SelectionLayer.Children.Count != 9) return;
        double left = Canvas.GetLeft(_selectedTextBox);
        double top = Canvas.GetTop(_selectedTextBox);
        double width = _selectedTextBox.Width;
        double height = _selectedTextBox.Height;
        var outline = (Border)SelectionLayer.Children[0];
        Canvas.SetLeft(outline, left);
        Canvas.SetTop(outline, top);
        outline.Width = width;
        outline.Height = height;

        for (int i = 0; i < _resizeHandles.Count; i++)
        {
            var handle = _resizeHandles[i];
            string direction = (string)handle.Tag;
            double x = direction.Contains('W') ? left - handle.Width / 2
                : direction.Contains('E') ? left + width - handle.Width / 2 : left + width / 2 - handle.Width / 2;
            double y = direction.Contains('N') ? top - handle.Height / 2
                : direction.Contains('S') ? top + height - handle.Height / 2 : top + height / 2 - handle.Height / 2;
            Canvas.SetLeft(handle, x);
            Canvas.SetTop(handle, y);
        }
        PositionTextFormattingToolbar();
    }

    private void PositionTextFormattingToolbar()
    {
        if (_selectedTextBox == null || TextFormattingToolbar.Visibility != Visibility.Visible) return;

        TextFormattingToolbar.Measure(new Size(Surface.Width, Surface.Height));
        double toolbarWidth = TextFormattingToolbar.DesiredSize.Width;
        double toolbarHeight = TextFormattingToolbar.DesiredSize.Height;
        double left = Canvas.GetLeft(_selectedTextBox);
        double top = Canvas.GetTop(_selectedTextBox);
        double right = left + _selectedTextBox.Width;
        double bottom = top + _selectedTextBox.Height;
        double gap = 10 * PixelsPerScreenUnit;

        var candidates = new (double X, double Y)[]
        {
            (left + (right - left - toolbarWidth) / 2, top - toolbarHeight - gap),
            (left + (right - left - toolbarWidth) / 2, bottom + gap),
            (right + gap, top + (bottom - top - toolbarHeight) / 2),
            (left - toolbarWidth - gap, top + (bottom - top - toolbarHeight) / 2)
        };

        int fit = Array.FindIndex(candidates, p =>
            p.X >= 0 && p.Y >= 0 &&
            p.X + toolbarWidth <= Surface.Width &&
            p.Y + toolbarHeight <= Surface.Height);

        double x = fit >= 0 ? candidates[fit].X
            : Math.Clamp(left, 0, Math.Max(0, Surface.Width - toolbarWidth));
        double y = fit >= 0 ? candidates[fit].Y
            : Math.Clamp(top - toolbarHeight - gap, 0, Math.Max(0, Surface.Height - toolbarHeight));

        Canvas.SetLeft(TextFormattingToolbar, x);
        Canvas.SetTop(TextFormattingToolbar, y);
    }

    private void ResizeHandle_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        if (_selectedTextBox == null || sender is not System.Windows.Controls.Primitives.Thumb handle) return;
        var box = _selectedTextBox;
        string direction = (string)handle.Tag;
        double left = Canvas.GetLeft(box), top = Canvas.GetTop(box);
        double right = left + box.Width, bottom = top + box.Height;
        double minWidth = 40 * PixelsPerScreenUnit, minHeight = 24 * PixelsPerScreenUnit;

        if (direction.Contains('W')) left = Math.Clamp(left + e.HorizontalChange, 0, right - minWidth);
        if (direction.Contains('E')) right = Math.Clamp(right + e.HorizontalChange, left + minWidth, Surface.Width);
        if (direction.Contains('N')) top = Math.Clamp(top + e.VerticalChange, 0, bottom - minHeight);
        if (direction.Contains('S')) bottom = Math.Clamp(bottom + e.VerticalChange, top + minHeight, Surface.Height);

        Canvas.SetLeft(box, left);
        Canvas.SetTop(box, top);
        box.Width = right - left;
        box.Height = bottom - top;
        PositionSelectionAdorner();
    }

    private void SelectTextBox(TextBox box)
    {
        _selectedTextBox = box;
        _loadingTextProperties = true;
        box.BorderBrush = Brushes.Transparent;
        box.BorderThickness = new Thickness(0);
        TextFormattingToolbar.Visibility = Visibility.Visible;
        double scale = PixelsPerScreenUnit;
        TextSizeBox.Text = Math.Round(box.FontSize / scale, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _textAlignment = box.TextAlignment;
        TextBoldButton.IsChecked = box.FontWeight == FontWeights.Bold;
        TextItalicButton.IsChecked = box.FontStyle == FontStyles.Italic;
        TextUnderlineButton.IsChecked = box.TextDecorations?.Contains(TextDecorations.Underline[0]) == true;
        _loadingTextProperties = false;
        UpdateSelectionAdorner();
        PositionTextFormattingToolbar();
    }

    private void TextSize_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = e.Text.Any(ch => ch < '0' || ch > '9');
    }

    private void TextStyle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingTextProperties || _selectedTextBox == null) return;
        var box = _selectedTextBox;
        double scale = PixelsPerScreenUnit;
        if (double.TryParse(TextSizeBox.Text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double fontSize))
            box.FontSize = Math.Clamp(fontSize, 6, 99) * scale;
        box.FontWeight = TextBoldButton.IsChecked == true ? FontWeights.Bold : FontWeights.Normal;
        box.FontStyle = TextItalicButton.IsChecked == true ? FontStyles.Italic : FontStyles.Normal;
        box.TextDecorations = TextUnderlineButton.IsChecked == true ? TextDecorations.Underline : null;
        box.TextAlignment = _textAlignment;
        box.InvalidateMeasure();
        box.InvalidateVisual();
        PositionSelectionAdorner();
        PositionTextFormattingToolbar();
    }

    private void DeleteText_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTextBox == null) return;
        var box = _selectedTextBox;
        double left = Canvas.GetLeft(box), top = Canvas.GetTop(box);
        _undo.Push(() => { TextLayer.Children.Add(box); Canvas.SetLeft(box, left); Canvas.SetTop(box, top); SelectTextBox(box); });
        TextLayer.Children.Remove(box);
        _selectedTextBox = null;
        UpdateSelectionAdorner();
    }

    private void TextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBox box) return;
        SelectTextBox(box);
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        _dragTextBox = box;
        _dragStartPoint = e.GetPosition(TextLayer);
        _dragStartLeft = Canvas.GetLeft(box);
        _dragStartTop = Canvas.GetTop(box);
        box.CaptureMouse();
        e.Handled = true;
    }

    private void TextBox_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragTextBox == null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(TextLayer);
        Canvas.SetLeft(_dragTextBox, Math.Clamp(_dragStartLeft + point.X - _dragStartPoint.X, 0, Math.Max(0, Surface.Width - _dragTextBox.Width)));
        Canvas.SetTop(_dragTextBox, Math.Clamp(_dragStartTop + point.Y - _dragStartPoint.Y, 0, Math.Max(0, Surface.Height - _dragTextBox.Height)));
    }

    private void TextBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragTextBox == null) return;
        _dragTextBox.ReleaseMouseCapture();
        _dragTextBox = null;
        PositionSelectionAdorner();
        e.Handled = true;
    }

    private void Eraser_Click(object sender, RoutedEventArgs e)
    {
        _textMode = false;
        TextLayer.IsHitTestVisible = false;
        TextFormattingToolbar.Visibility = Visibility.Collapsed;
        TextButton.Opacity = 0.5;
        Ink.EditingMode = InkCanvasEditingMode.EraseByStroke;
        Ink.Cursor = Cursors.Cross;
        EraserButton.Opacity = 1;
        PenButton.Opacity = MarkerButton.Opacity = 0.5;
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0) return;
        _undo.Pop().Invoke();
    }

    /// <summary>Picture + drawings at full resolution.</summary>
    private BitmapSource Render()
    {
        Surface.UpdateLayout();
        var oldVisibility = SelectionLayer.Visibility;
        var oldOverlayVisibility = EditorOverlayLayer.Visibility;
        SelectionLayer.Visibility = Visibility.Collapsed;
        EditorOverlayLayer.Visibility = Visibility.Collapsed;
        try
        {
            Surface.UpdateLayout();
            var rtb = new RenderTargetBitmap(_image.PixelWidth, _image.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(Surface);
            rtb.Freeze();
            return rtb;
        }
        finally
        {
            SelectionLayer.Visibility = oldVisibility;
            EditorOverlayLayer.Visibility = oldOverlayVisibility;
            Surface.UpdateLayout();
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetImage(Render()); Flash(L.T("Скопировано")); }
        catch { Flash(L.T("Буфер обмена занят")); }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var path = CaptureService.SavePng(Render());
        Flash(L.T("Сохранено"));
        if (Settings.Current.ScreenshotReveal) CaptureService.Reveal(path);

    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Ocr_Click(object sender, RoutedEventArgs e) => await RunOcrAsync();

    public async Task RunOcrAsync()
    {
        ShowResult(L.T("ТЕКСТ"), L.T("Распознаю…"));
        try
        {
            _ocrText = await CaptureService.RecognizeTextAsync(_image);
            ShowResult(L.T("ТЕКСТ"), _ocrText.Length > 0 ? _ocrText : L.T("Текст не найден"));
        }
        catch (Exception ex) { ShowResult(L.T("ТЕКСТ"), ex.Message); }
    }

    private async void Translate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_ocrText)) await RunOcrAsync();
        if (string.IsNullOrEmpty(_ocrText)) return;
        var to = Loc.Lang;
        ShowResult(L.T("ПЕРЕВОД"), L.T("Перевожу…"));
        try
        {
            var (text, from, target) = await CaptureService.TranslateDetailedAsync(_ocrText, to);
            ShowResult(L.F("ПЕРЕВОД {0} → {1}", from.ToUpperInvariant(), target.ToUpperInvariant()), text);
        }
        catch { ShowResult(L.T("ПЕРЕВОД"), L.T("Нет связи с сервисом перевода")); }
    }

    private void Qr_Click(object sender, RoutedEventArgs e)
    {
        var text = CaptureService.DecodeQr(_image);
        _link = Services.SafeShell.IsWebUrl(text) ? text : null;
        ShowResult(L.T("QR-КОД"), text ?? L.T("QR-код не найден"));
    }

    private void ShowResult(string title, string text)
    {
        ResultPanel.Visibility = Visibility.Visible;
        ResultTitle.Text = title;
        ResultText.Text = text;
        OpenLinkButton.Visibility = _link != null && title.StartsWith("QR") ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(ResultText.Text); Flash(L.T("Скопировано")); } catch (Exception ex) { Log.Write("screenshot editor: copy text: " + ex.GetType().Name + ": " + ex.Message); }
    }

    private void OpenLink_Click(object sender, RoutedEventArgs e)
    {
        Services.SafeShell.OpenUrl(_link);
    }

    private void Flash(string text) => (Application.Current.MainWindow as MainWindow)?.ShowToast("", text, null);

    private void Toolbar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement fe && fe.TemplatedParent is Button) return;
        DragMove();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox) Undo_Click(this, e);
        else if (e.Key == Key.Delete && _selectedTextBox != null && !TextLayer.IsKeyboardFocusWithin) DeleteText_Click(this, e);
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && !ResultText.IsKeyboardFocusWithin && !TextLayer.IsKeyboardFocusWithin) Copy_Click(this, e);
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) Save_Click(this, e);
    }
}
