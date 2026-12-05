using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>Timer, clipboard history, notes, calendar tabs and dropping files on the island.</summary>
public partial class MainWindow
{
    // ================================================================ timer tab

    private static readonly int[] TimerPresetMinutes = [1, 3, 5, 10, 15, 25, 45, 60];

    private void InitTimerPage()
    {
        foreach (var m in TimerPresetMinutes)
        {
            var b = new Button
            {
                Style = (Style)FindResource("Pill"),
                Content = m < 60 ? L.F("{0} мин", m) : L.T("1 ч"),
                Padding = new Thickness(11, 5, 11, 5),
                Margin = new Thickness(0, 0, 6, 6),
            };
            b.Click += (_, _) =>
            {
                _timer.SetKind(TimerKind.Timer);
                _timer.SetDuration(TimeSpan.FromMinutes(m));
                TimerMinutesBox.Text = m.ToString();
                _timer.Start();
                RenderTimer();
            };
            TimerPresets.Children.Add(b);
        }
        RenderTimer();
    }

    private void TimerMode_Checked(object sender, RoutedEventArgs e)
    {
        if (TimerPresets == null) return; // XAML still loading
        var kind = TimerModePomodoro.IsChecked == true ? TimerKind.Pomodoro
                 : TimerModeStopwatch.IsChecked == true ? TimerKind.Stopwatch : TimerKind.Timer;
        if (_timer.Kind != kind)
        {
            if (_focusByPomodoro) { FocusMode.End(); _focusByPomodoro = false; }
            _timer.SetKind(kind);
            if (kind == TimerKind.Timer && int.TryParse(TimerMinutesBox.Text, out var m) && m > 0)
                _timer.SetDuration(TimeSpan.FromMinutes(m));
        }
        RenderTimer();
    }

    private void RenderTimer()
    {
        if (TimerPresets == null) return;
        var kind = _timer.Kind;
        (kind == TimerKind.Pomodoro ? TimerModePomodoro : kind == TimerKind.Stopwatch ? TimerModeStopwatch : TimerModeTimer).IsChecked = true;
        TimerPresets.Visibility = kind == TimerKind.Timer ? Visibility.Visible : Visibility.Collapsed;
        TimerCustomRow.Visibility = kind == TimerKind.Timer ? Visibility.Visible : Visibility.Collapsed;
        PomodoroFocusSwitch.Visibility = kind == TimerKind.Pomodoro ? Visibility.Visible : Visibility.Collapsed;
        UpdateTimerPage();
        Remeasure();
    }

    private void UpdateTimerPage()
    {
        TimerBig.Text = _timer.Display;
        TimerPhase.Text = _timer.Phase;
        TimerRing.Data = _timer.Progress > 0 ? RingGeometry(132, 7, _timer.Progress) : null;
        TimerRing.Stroke = (Brush)FindResource(_timer.Kind == TimerKind.Pomodoro && !_timer.PomodoroWork ? "AccentBlue" : "Accent");
        TimerStartButton.Content = _timer.Running ? L.T("Пауза") : _timer.Active ? L.T("Продолжить") : L.T("Старт");
    }

    private void TimerStart_Click(object sender, RoutedEventArgs e)
    {
        if (_timer.Running) { _timer.Pause(); UpdateTimerPage(); return; }

        if (_timer.Kind == TimerKind.Timer && !_timer.Active)
        {
            if (!int.TryParse(TimerMinutesBox.Text.Trim(), out var m) || m <= 0 || m > 600) m = 5;
            _timer.SetDuration(TimeSpan.FromMinutes(m));
        }
        _timer.Start();
        if (_timer.Kind == TimerKind.Pomodoro && _timer.PomodoroWork && _settings.PomodoroFocus && !FocusMode.IsOn)
        {
            FocusMode.Start(_timer.Remaining);
            _focusByPomodoro = true;
        }
        UpdateTimerPage();
    }

    private void TimerReset_Click(object sender, RoutedEventArgs e)
    {
        _timer.Reset();
        if (_focusByPomodoro) { FocusMode.End(); _focusByPomodoro = false; }
        UpdateTimerPage();
    }

    private void TimerMinutesBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        TimerStart_Click(sender, e);
        Keyboard.ClearFocus();
    }

    private void PomodoroFocus_Click(object sender, RoutedEventArgs e)
    {
        _settings.PomodoroFocus = PomodoroFocusSwitch.IsChecked == true;
        _settings.Save();
    }

    // ================================================================ clipboard history

    private sealed record ClipItem(string? Text, BitmapSource? Image, string[]? Files, DateTime At);

    private readonly List<ClipItem> _clips = [];
    private IntPtr _lastExternalWindow;

    private bool OwnsWindow(IntPtr h)
    {
        Native.GetWindowThreadProcessId(h, out uint pid);
        return pid == (uint)Environment.ProcessId;
    }

    /// <summary>
    /// Password managers (KeePass, Bitwarden, 1Password, Windows itself…) mark copied secrets as
    /// "not for clipboard history / monitors". Such copies never enter the island's history.
    /// </summary>
    private static bool IsPrivateClip()
    {
        try
        {
            if (Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing")) return true;
            if (Clipboard.ContainsData("Clipboard Viewer Ignore")) return true;
            foreach (var f in new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
            {
                if (!Clipboard.ContainsData(f)) continue;
                if (Clipboard.GetData(f) is System.IO.MemoryStream ms && ms.Length >= 4)
                {
                    var b = ms.ToArray();
                    if (BitConverter.ToInt32(b, 0) == 0) return true;
                }
            }
        }
        catch { /* clipboard busy: the copy is read (or skipped) as usual */ }
        return false;
    }

    private async Task OnClipboardChanged()
    {
        UiStep("clipboard");
        if (IsPrivateClip()) return;
        ClipItem? item = null;
        for (int attempt = 0; attempt < 3 && item == null; attempt++)
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    var t = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(t) && t.Length < 200_000) item = new ClipItem(t, null, null, DateTime.Now);
                }
                else if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    if (img != null) { img.Freeze(); item = new ClipItem(null, img, null, DateTime.Now); }
                }
                else if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList().Cast<string>().ToArray();
                    if (files.Length > 0) item = new ClipItem(null, null, files, DateTime.Now);
                }
                break;
            }
            catch { await Task.Delay(60); } // clipboard busy
        }
        if (item == null) return;

        if (item.Text != null) _clips.RemoveAll(c => c.Text == item.Text); // copying again moves it up
        _clips.Insert(0, item);
        if (_clips.Count > 30) _clips.RemoveRange(30, _clips.Count - 30);
        if (_mode == Mode.Expanded && TabClip.IsChecked == true && ClipSegHistory.IsChecked == true) RenderClipboard();
    }

    private void RenderClipboard()
    {
        ClipList.Children.Clear();
        if (_clips.Count == 0)
        {
            ClipList.Children.Add(new TextBlock { Text = L.T("Скопируйте что-нибудь (Ctrl+C) — оно появится здесь"), Style = (Style)FindResource("Muted"), Margin = new Thickness(4, 6, 0, 6) });
            Remeasure();
            return;
        }
        foreach (var c in _clips)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement content = c.Image != null
                ? new Image { Source = c.Image, MaxHeight = 70, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform }
                : new TextBlock
                {
                    Text = c.Text ?? string.Join(", ", c.Files!.Select(Path.GetFileName)),
                    TextWrapping = TextWrapping.Wrap, MaxHeight = 38, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12.5,
                };
            row.Children.Add(content);
            var time = new TextBlock
            {
                Text = (c.Files != null ? L.T("файлы · ") : "") + c.At.ToString("HH:mm"),
                Style = (Style)FindResource("Muted"), FontSize = 10.5, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top,
            };
            Grid.SetColumn(time, 1);
            row.Children.Add(time);

            var tile = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand, Child = row };
            tile.MouseEnter += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "TileBgHover");
            tile.MouseLeave += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "TileBg");
            var item = c;
            tile.MouseLeftButtonUp += async (_, _) => await PasteClipAsync(item);
            ClipList.Children.Add(tile);
        }
        Remeasure();
    }

    private async Task PasteClipAsync(ClipItem c)
    {
        try
        {
            if (c.Text != null) Clipboard.SetText(c.Text);
            else if (c.Image != null) Clipboard.SetImage(c.Image);
            else if (c.Files != null) FileDropActions.CopyFiles(c.Files);
        }
        catch { ShowToast("", L.T("Буфер обмена занят"), null); return; }

        SetMode(Mode.Compact);
        var target = _lastExternalWindow;
        if (target != IntPtr.Zero && Native.IsWindow(target))
        {
            Native.SetForegroundWindow(target);
            await Task.Delay(160);
            // Ctrl+V into the window the user was typing in
            Native.keybd_event(0x11, 0, 0, UIntPtr.Zero);
            Native.keybd_event(0x56, 0, 0, UIntPtr.Zero);
            Native.keybd_event(0x56, 0, 2, UIntPtr.Zero);
            Native.keybd_event(0x11, 0, 2, UIntPtr.Zero);
        }
        else ShowToast("", L.T("Скопировано"), L.T("Вставьте Ctrl+V"));
    }

    private void ClipClear_Click(object sender, RoutedEventArgs e)
    {
        if (ClipSegShelf.IsChecked == true) { _settings.Shelf.Clear(); _settings.Save(); }
        else if (ClipSegText.IsChecked == true) { TextToolsBox.Clear(); QrFrame.Visibility = Visibility.Collapsed; }
        else _clips.Clear();
        RenderClipSection();
    }

    // ================================================================ drop files on the island

    private string[] _dropped = [];

    private void Island_DragEnter(object sender, DragEventArgs e)
    {
        if (_draggingOut || !e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
        if (_mode == Mode.Expanded && HomeApps.IsVisible) { e.Effects = DragDropEffects.Link; return; }   // pin to the apps row
        if (_mode == Mode.Drop && DropActions.Visibility == Visibility.Visible) return;
        ShowDropTarget();
    }

    /// <summary>A file is being dragged over the island: "drop it here".</summary>
    private void ShowDropTarget()
    {
        _dropped = [];
        DropCoreView.Reset();
        DropCoreView.Glyph = "\uE898";   // an arrow up: "in here"
        DropCoreView.Near(true);
        DropTitle.Text = L.T("Отпустите файл на острове");
        DropSubtitle.Text = L.T("Поделиться, ZIP, конвертировать или сжать картинку");
        DropActions.Visibility = Visibility.Collapsed;
        if (_hidden) ShowIsland();
        SetMode(Mode.Drop);
        Kick(2);
    }

    private void Island_DragLeave(object sender, DragEventArgs e)
    {
        var p = e.GetPosition(Island);
        bool outside = p.X < 0 || p.Y < 0 || p.X > Island.ActualWidth || p.Y > Island.ActualHeight;
        if (outside) DropCoreView.Near(false);
        if (outside && _dropped.Length == 0 && _mode == Mode.Drop) SetMode(Mode.Compact);
    }

    private void Island_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        e.Handled = true;
        if (_mode == Mode.Expanded && HomeApps.IsVisible)
        {
            if (OverApps(e)) { AddApps(files); return; }
            SetMode(Mode.Drop);   // dropped elsewhere on Home: the usual file actions
        }
        ShowDropped(files);
    }

    private void ShowDropped(string[] files)
    {
        _dropped = files;

        long size = files.Where(File.Exists).Sum(f => new FileInfo(f).Length);
        bool images = files.All(f => File.Exists(f) && FileDropActions.IsImage(f));
        DropCoreView.Glyph = images ? "" : files.Any(Directory.Exists) ? "" : "";
        DropCoreView.Gulp();
        DropTitle.Text = files.Length == 1 ? Path.GetFileName(files[0].TrimEnd('\\')) : L.F("{0} файла(ов)", files.Length);
        DropSubtitle.Text = size > 0 ? DownloadWatcher.FormatBytes(size) : L.T("папка");

        DropActions.Children.Clear();
        AddDropAction("\uE7B8", L.T("На полку"), () => { AddToShelf(files); Done(L.T("На полке"), L.F("{0} файл(ов) ждут во вкладке «Буфер → Полка»", _settings.Shelf.Count)); });
        AddDropAction("", L.T("Поделиться"), () => FileDropActions.Share(_hwnd, files), keepOpen: true);
        AddDropAction("", L.T("Копировать для вставки"), () => { FileDropActions.CopyFiles(files); Done(L.T("Файлы в буфере"), L.T("Вставьте в Telegram, чат или папку: Ctrl+V")); });
        AddDropAction("", L.T("В ZIP"), () => _ = WorkOnDrop(files, L.T("Сжимаю в ZIP"), L.T("Архив готов"), p => FileDropActions.Zip(files, p)));
        if (images)
        {
            AddDropAction("", L.T("В JPG"), () => _ = WorkOnDrop(files, L.T("Перевожу в JPG"), L.T("Готово"), p => EachImage(files, p, f => FileDropActions.ConvertImage(f, "jpg"))));
            AddDropAction("", L.T("В PNG"), () => _ = WorkOnDrop(files, L.T("Перевожу в PNG"), L.T("Готово"), p => EachImage(files, p, f => FileDropActions.ConvertImage(f, "png"))));
            AddDropAction("", L.T("Сжать фото"), () => _ = WorkOnDrop(files, L.T("Сжимаю фото"), L.T("Фото сжато"), p => EachImage(files, p, f => FileDropActions.ConvertImage(f, "jpg", 72, 1920))));
        }
        AddDropAction("", L.T("Копировать путь"), () => { Clipboard.SetText(string.Join(Environment.NewLine, files)); Done(L.T("Путь скопирован"), null); });
        AddDropAction("", L.T("Закрыть"), () => { _dropped = []; SetMode(Mode.Compact); }, keepOpen: true);

        DropActions.Visibility = Visibility.Visible;
        MorphTo(TargetSize(Mode.Drop));
        Kick(3);
    }

    private void AddDropAction(string glyph, string label, Action run, bool keepOpen = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
        content.Children.Add(new TextBlock { Text = label });
        var b = new Button { Style = (Style)FindResource("Pill"), Content = content, Margin = new Thickness(0, 0, 6, 6) };
        b.Click += async (_, _) =>
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait;
                await Dispatcher.InvokeAsync(run, System.Windows.Threading.DispatcherPriority.Background);
            }
            catch (Exception ex)
            {
                Log.Write("drop action: " + ex);
                ShowToast("", L.T("Не получилось"), ex.Message);
            }
            finally { Mouse.OverrideCursor = null; }
        };
        DropActions.Children.Add(b);
    }

    /// <summary>The zone is at work (ZIP, converting): the island stays open until it is done.</summary>
    private bool _dropWorking;

    /// <summary>
    /// A slow action on the dropped files (File drop): on a background thread, its progress on the circle's ring
    /// and in the line under the name ("12 MB of 40 MB"); at the end the circle goes green and the lines roll over
    /// to the result, and a moment later the usual notice with the file to open.
    /// </summary>
    private async Task WorkOnDrop(string[] files, string working, string doneTitle, Func<IProgress<double>, string> work)
    {
        if (_dropWorking) return;
        _dropWorking = true;
        DropActions.Visibility = Visibility.Collapsed;
        MorphTo(TargetSize(Mode.Drop));
        long total = await Task.Run(() => FileDropActions.SizeOf(files));
        DropTitle.Text = working;
        DropSubtitle.Text = L.F("{0} из {1}", DownloadWatcher.FormatBytes(0), DownloadWatcher.FormatBytes(total));
        DropCoreView.Begin();
        var progress = new Progress<double>(p =>
        {
            DropCoreView.SetProgress(p);
            DropSubtitle.Text = L.F("{0} из {1}", DownloadWatcher.FormatBytes(p * total), DownloadWatcher.FormatBytes(total));
        });
        string result;
        try { result = await Task.Run(() => work(progress)); }
        catch (Exception ex)
        {
            Log.Write("drop action: " + ex);
            _dropWorking = false;
            DropCoreView.Reset();
            _dropped = [];
            ShowToast("\uE783", L.T("Не получилось"), ex.Message);
            return;
        }
        var full = new TaskCompletionSource();
        DropCoreView.Finish(() =>
        {
            DropTitle.Text = doneTitle;
            DropSubtitle.Text = Path.GetFileName(result) + " · " + DownloadWatcher.FormatBytes(File.Exists(result) ? new FileInfo(result).Length : 0);
            full.TrySetResult();
        });
        await full.Task;
        await Task.Delay(1400);   // the green and the check, then the notice with the file
        _dropWorking = false;
        Done(doneTitle, null, result);
    }

    /// <summary>Runs one job per image, reporting how many are done; the last result is the one to show.</summary>
    private static string EachImage(string[] files, IProgress<double> progress, Func<string, string> job)
    {
        string last = "";
        for (int i = 0; i < files.Length; i++) { last = job(files[i]); progress.Report((i + 1.0) / files.Length); }
        return last;
    }

    private void Done(string title, string? text, string? file = null)
    {
        _dropped = [];
        Action? open = file == null ? null
            : () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
        ShowToast("", title, text ?? (file != null ? Path.GetFileName(file) : null), open, (Brush)FindResource("Accent"), ms: 4000);
    }
}
