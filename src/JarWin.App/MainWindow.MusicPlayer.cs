using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Local music files played by JarWin in the Music tab. The Windows media controls drive the island
/// like they do for any other player. What has not played for five minutes is closed and its memory freed.
/// </summary>
public partial class MainWindow
{
    private readonly AtollPlayer _player = new();
    private WebView2CompositionControl? _musicWeb;
    private string _musicStartUrl = "";
    private MusicPlayers.Player? _musicSite;                        // the site that is open
    private MusicPlayers.Player _musicSource = MusicPlayers.All[0]; // the chip that is chosen
    private bool _musicFullView;                                    // expanded player layout
    private string _musicSubfolder = "";
    private string _musicCurrentFolder = "";
    private List<string> _musicCurrentFiles = [];
    private Point _musicDragStart;
    private const string MusicFileDragFormat = "JarWin.Atoll.MusicFilePath";
    private int _musicSearch;
    private DateTime _musicPlayedAt = DateTime.Now;
    private readonly System.Windows.Threading.DispatcherTimer _musicIdleTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private static readonly TimeSpan MusicIdle = TimeSpan.FromMinutes(5);

    private bool MusicSiteShown => _musicWeb != null && _musicSource == _musicSite && !_musicFullView;

    private void InitMusicPlayer()
    {
        _player.Failed += () => Dispatcher.BeginInvoke(MusicFailed);
        _media.OwnSeek = _player.Seek;
        _musicIdleTimer.Tick += (_, _) => ReleaseIdleMusic();
        _musicSource = MusicPlayers.ById(_settings.MusicSource);
        if (_settings.MusicSource != _musicSource.Id) { _settings.MusicSource = _musicSource.Id; _settings.Save(); }
        MusicWebHost.SizeChanged += (_, _) =>
            MusicWebHost.Clip = new RectangleGeometry(new Rect(0, 0, MusicWebHost.ActualWidth, MusicWebHost.ActualHeight), 17, 17);
        RefreshMusicPlaylists();
        ShowMusicPart();
    }

    private void MusicFailed() => ShowToast("\uE783", L.T("Не удалось включить"), L.T("Проверьте выбранный аудиофайл"));

    /// <summary>Changes the internal music source; retained for tests and future source providers.</summary>
    private void PickMusicSource(string id)
    {
        _musicSource = MusicPlayers.ById(id);
        _settings.MusicSource = id;
        _settings.Save();
        _musicFullView = false;
        _musicSubfolder = "";
        ClearMusicResults();
        if (_musicSource.IsSite)
        {
            if (_musicSite == _musicSource) ShowMusicPart();
            else _ = OpenMusicSiteAsync(_musicSource, _musicSource.Home);
        }
        else _ = SearchMusicAsync();
    }

    /// <summary>The site with a one-line player, or the full player with what was found under it.</summary>
    private void ShowMusicPart()
    {
        bool site = MusicSiteShown;
        MusicPlaylistsPanel.Visibility = !site && _musicSource.Id == "files" ? Visibility.Visible : Visibility.Collapsed;
        MusicFull.Visibility = site ? Visibility.Collapsed : Visibility.Visible;
        MusicBar.Visibility = MusicWebFrame.Visibility = site ? Visibility.Visible : Visibility.Collapsed;
        MusicPage.Width = site ? 760 : 720;
        RefreshMusicButtons();
        RemeasureMusic();
    }

    private void RefreshMusicButtons()
    {
        static Visibility On(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        bool open = _musicWeb != null && _musicSource == _musicSite;
        MusicBackButton.Visibility = On(MusicSiteShown);
        MusicFolderButton.Visibility = On(_musicSource.Id == "files");
        MusicViewButton.Visibility = On(open);
        MusicViewButton.Content = MusicSiteShown ? "\uE70D" : "\uE70E";
        MusicStopButton.Visibility = On(_musicWeb != null || _player.Open);
        MusicSortButton.Visibility = On(_musicSource.Id == "files" && _musicCurrentFiles.Count > 1);
    }

    private void RemeasureMusic() { if (_mode == Mode.Expanded && TabMusic.IsChecked == true) Remeasure(); }

    private void ClearMusicResults()
    {
        _musicSearch++;   // a search still running belongs to the previous source
        MusicResults.Children.Clear();
        _musicCurrentFiles.Clear();
        _musicCurrentFolder = "";
        MusicSortButton.Visibility = Visibility.Collapsed;
        MusicResultsScroll.Visibility = Visibility.Collapsed;
    }

    private void MusicView_Click(object sender, RoutedEventArgs e) { _musicFullView = !_musicFullView; ShowMusicPart(); }

    private void MusicBack_Click(object sender, RoutedEventArgs e) { if (_musicWeb?.CoreWebView2 is { CanGoBack: true } c) c.GoBack(); }

    private void MusicQuery_TextChanged(object sender, TextChangedEventArgs e) =>
        MusicQueryHint.Visibility = MusicQuery.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void MusicQuery_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) _ = SearchMusicAsync(); }

    private async Task SearchMusicAsync()
    {
        var p = _musicSource;
        var query = MusicQuery.Text.Trim();
        _musicFullView = false;
        ClearMusicResults();
        if (p.IsSite) { await OpenMusicSiteAsync(p, MusicPlayers.AddressFor(p, query)); return; }

        ShowMusicPart();
        int search = _musicSearch;
        try
        {
            if (p.Id == "radio")
            {
                MusicNote(L.T("Ищу станции…"));
                var found = await RadioDirectory.SearchAsync(query);
                if (search != _musicSearch) return;
                MusicResults.Children.Clear();
                StationRows(found);
                if (found.Count == 0) MusicNote(L.T("Ничего не найдено"));
            }
            else
            {
                var folder = _musicSubfolder.Length > 0 ? _musicSubfolder : _settings.MusicFolder;
                if (folder.Length == 0) { MusicNote(L.T("Выберите папку с музыкой")); return; }
                var found = await Task.Run(() => MusicPlayers.FindFiles(folder, query));
                if (search != _musicSearch) return;
                _musicCurrentFolder = folder;
                _settings.MusicPlaylistOrder ??= [];
                if (_settings.MusicPlaylistOrder.TryGetValue(folder, out var savedOrder) && savedOrder.Count > 0)
                {
                    var rank = savedOrder.Select((path, index) => (path, index))
                        .ToDictionary(x => x.path, x => x.index, StringComparer.OrdinalIgnoreCase);
                    found = found.OrderBy(path => rank.TryGetValue(path, out var index) ? index : int.MaxValue)
                        .ThenBy(path => path, StringComparer.CurrentCultureIgnoreCase).ToList();
                }
                _musicCurrentFiles = found;
                RenderMusicFiles();
                if (found.Count == 0) MusicNote(L.T("Ничего не найдено"));
            }
        }
        catch (Exception ex)
        {
            Log.Write("music: search: " + ex.GetType().Name + ": " + ex.Message);
            if (search != _musicSearch) return;
            MusicResults.Children.Clear();
            MusicNote(L.T("Поиск не удался"));
        }
        RemeasureMusic();
    }

    /// <summary>Playlists are explicit folders chosen by the user; no automatic playlist discovery.</summary>
    private void MusicPlaylistAdd_Click(object sender, RoutedEventArgs e)
    {
        if (Settings.ReadOnly) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Выберите папку для нового плейлиста") };
        if (dialog.ShowDialog() != true) return;

        string folder;
        try
        {
            var selected = Path.GetFullPath(dialog.FolderName);
            var root = Path.GetPathRoot(selected);
            folder = root != null && string.Equals(selected.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                ? root : selected.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex)
        {
            Log.Write("music: playlist path: " + ex.GetType().Name + ": " + ex.Message);
            return;
        }
        if (!Directory.Exists(folder)) return;
        if (_settings.MusicPlaylists.Any(p => string.Equals(p, folder, StringComparison.OrdinalIgnoreCase)))
        {
            ShowToast("\uE8B7", L.T("Плейлист уже добавлен"), Path.GetFileName(folder));
            return;
        }

        _settings.MusicPlaylists.Add(folder);
        _settings.Save();
        RefreshMusicPlaylists();
    }

    private void RefreshMusicPlaylists()
    {
        MusicPlaylistsList.Children.Clear();
        _settings.MusicPlaylists ??= [];
        foreach (var folder in _settings.MusicPlaylists.ToList())
        {
            string label;
            try { label = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)); }
            catch { label = folder; }
            if (string.IsNullOrWhiteSpace(label)) label = folder;

            var play = new Button
            {
                Style = (Style)FindResource("ToolChip"),
                Content = label,
                FontSize = 11,
                Height = 30,
                Padding = new Thickness(7, 4, 7, 4),
                Margin = new Thickness(0, 0, 3, 4),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                ToolTip = folder,
                IsEnabled = Directory.Exists(folder)
            };
            play.Click += (_, _) =>
            {
                if (!Directory.Exists(folder)) return;
                _musicSource = MusicPlayers.ById("files");
                _settings.MusicSource = _musicSource.Id;
                _settings.Save();
                _musicSubfolder = folder;
                MusicQuery.Clear();
                ShowMusicPart();
                _ = SearchMusicAsync();
            };

            var remove = new Button
            {
                Style = (Style)FindResource("IconButton"),
                Content = "\uE74D",
                FontSize = 10,
                Width = 25,
                Height = 28,
                Margin = new Thickness(0, 0, 0, 4),
                ToolTip = L.T("Убрать плейлист")
            };
            remove.Click += (_, _) =>
            {
                _settings.MusicPlaylists.Remove(folder);
                _settings.Save();
                RefreshMusicPlaylists();
            };

            var row = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(play);
            MusicPlaylistsList.Children.Add(row);
        }

        if (_settings.MusicPlaylists.Count == 0)
            MusicPlaylistsList.Children.Add(new TextBlock
            {
                Text = L.T("Добавьте папку"),
                Style = (Style)FindResource("Muted"),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(3, 6, 3, 0)
            });
    }

    private void MusicNote(string text)
    {
        MusicResults.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 4, 0, 4) });
        MusicResultsScroll.Visibility = Visibility.Visible;
        RemeasureMusic();
    }

    private void StationRows(IEnumerable<RadioDirectory.Station> stations)
    {
        foreach (var s in stations)
        {
            bool Liked() => _settings.RadioLiked.Any(x => x.Url == s.Url);
            var heart = new Button { Style = (Style)FindResource("IconButton"), Content = Liked() ? "\uEB52" : "\uEB51", FontSize = 12, Width = 28, Height = 28 };
            heart.Click += (_, _) =>
            {
                if (Liked()) _settings.RadioLiked.RemoveAll(x => x.Url == s.Url); else _settings.RadioLiked.Insert(0, s);
                _settings.Save();
                heart.Content = Liked() ? "\uEB52" : "\uEB51";
            };
            MusicRow("\uE93E", s.Name, s.Info, () => { PlayOwn(() => _player.PlayRadio(s)); _ = RadioDirectory.CountAsync(s); }, heart);
        }
    }

    private void RenderMusicFiles()
    {
        MusicResults.Children.Clear();
        var files = _musicCurrentFiles.ToList();
        for (int i = 0; i < files.Count; i++)
        {
            int at = i;
            var path = files[i];
            MusicRow("\uE8D6", Path.GetFileNameWithoutExtension(path), "",
                () => PlayOwn(() => _player.PlayFiles(files, at)), filePath: path);
        }
        MusicSortButton.Visibility = _musicCurrentFiles.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        MusicResultsScroll.Visibility = _musicCurrentFiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MusicSort_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        void Add(string label, Action sort)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => { sort(); SaveMusicPlaylistOrder(); RenderMusicFiles(); };
            menu.Items.Add(item);
        }

        Add(L.T("Название · А–Я"), () =>
            _musicCurrentFiles = _musicCurrentFiles
                .OrderBy(path => Path.GetFileNameWithoutExtension(path), StringComparer.CurrentCultureIgnoreCase).ToList());
        Add(L.T("Название · Я–А"), () =>
            _musicCurrentFiles = _musicCurrentFiles
                .OrderByDescending(path => Path.GetFileNameWithoutExtension(path), StringComparer.CurrentCultureIgnoreCase).ToList());
        Add(L.T("Сначала новые"), () =>
            _musicCurrentFiles = _musicCurrentFiles.OrderByDescending(LastWriteTime).ToList());
        Add(L.T("Сначала старые"), () =>
            _musicCurrentFiles = _musicCurrentFiles.OrderBy(LastWriteTime).ToList());
        DateTime LastWriteTime(string path)
        {
            try { return File.GetLastWriteTimeUtc(path); }
            catch { return DateTime.MinValue; }
        }

        MusicSortButton.ContextMenu = menu;
        menu.PlacementTarget = MusicSortButton;
        menu.IsOpen = true;
    }

    private void SaveMusicPlaylistOrder()
    {
        // Search results are only a subset of a playlist: never overwrite the full saved order from a filtered view.
        if (Settings.ReadOnly || string.IsNullOrWhiteSpace(_musicCurrentFolder) || !string.IsNullOrWhiteSpace(MusicQuery.Text)) return;
        _settings.MusicPlaylistOrder ??= [];
        _settings.MusicPlaylistOrder[_musicCurrentFolder] = _musicCurrentFiles.ToList();
        _settings.Save();
    }

    private void MusicFileRow_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = string.IsNullOrWhiteSpace(MusicQuery.Text) && e.Data.GetDataPresent(MusicFileDragFormat) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void MusicFileRow_Drop(object sender, DragEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(MusicQuery.Text)
            || sender is not FrameworkElement row || row.Tag is not string target
            || e.Data.GetData(MusicFileDragFormat) is not string source) return;
        int from = _musicCurrentFiles.FindIndex(path => string.Equals(path, source, StringComparison.OrdinalIgnoreCase));
        int to = _musicCurrentFiles.FindIndex(path => string.Equals(path, target, StringComparison.OrdinalIgnoreCase));
        if (from < 0 || to < 0) return;

        bool afterTarget = e.GetPosition(row).Y >= row.ActualHeight / 2;
        int insertAt = to + (afterTarget ? 1 : 0);
        if (from < insertAt) insertAt--;
        if (from == insertAt) { e.Handled = true; return; }

        var moved = _musicCurrentFiles[from];
        _musicCurrentFiles.RemoveAt(from);
        _musicCurrentFiles.Insert(Math.Clamp(insertAt, 0, _musicCurrentFiles.Count), moved);
        SaveMusicPlaylistOrder();
        RenderMusicFiles();
        e.Handled = true;
    }

    private void MusicFileRow_MouseMove(object sender, MouseEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(MusicQuery.Text) || e.LeftButton != MouseButtonState.Pressed
            || sender is not FrameworkElement dragSurface || dragSurface.Tag is not string path) return;
        var delta = e.GetPosition(dragSurface) - _musicDragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var data = new DataObject();
        data.SetData(MusicFileDragFormat, path);
        e.Handled = true;
        DragDrop.DoDragDrop(dragSurface, data, DragDropEffects.Move);
    }

    private void MusicRow(string icon, string title, string info, Action play, Button? extra = null, string? filePath = null)
    {
        bool canReorder = filePath != null && string.IsNullOrWhiteSpace(MusicQuery.Text);
        var line = new Grid { Width = 630 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(canReorder ? 30 : 26) });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sign = new TextBlock { Text = icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var right = new TextBlock { Text = info, FontSize = 11, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        sign.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        right.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
        Grid.SetColumn(name, 1);
        Grid.SetColumn(right, 2);
        line.Children.Add(sign);
        line.Children.Add(name);
        line.Children.Add(right);
        var b = new Button { Style = (Style)FindResource("GhostPill"), Padding = new Thickness(8, 6, 8, 6), Content = line };
        b.Click += (_, _) => play();
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 2), Tag = filePath, AllowDrop = canReorder };
        if (canReorder)
        {
            // Reordering is deliberately limited to this dedicated grip; clicking or dragging
            // anywhere on the song surface keeps its normal play/select behavior.
            var gripGlyph = new TextBlock
            {
                Text = "⠿",
                FontFamily = new FontFamily("Segoe UI Symbol"),
                FontSize = 19,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)FindResource("Fg3"),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Перетащить песню")
            };
            var grip = new Border
            {
                Width = 26,
                Height = 30,
                Margin = new Thickness(0, 0, 4, 0),
                CornerRadius = new CornerRadius(7),
                Background = Brushes.Transparent,
                Child = gripGlyph,
                Tag = filePath,
                Cursor = Cursors.Hand
            };
            grip.MouseEnter += (_, _) => gripGlyph.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            grip.MouseLeave += (_, _) => gripGlyph.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
            grip.PreviewMouseLeftButtonDown += (_, e) => _musicDragStart = e.GetPosition(grip);
            grip.PreviewMouseMove += MusicFileRow_MouseMove;
            // Use the familiar hand pointer instead of the system move/ghost cursor.
            grip.GiveFeedback += (_, e) =>
            {
                e.UseDefaultCursors = false;
                Mouse.SetCursor(Cursors.Hand);
                e.Handled = true;
            };
            DockPanel.SetDock(grip, Dock.Left);
            row.Children.Add(grip);
            row.PreviewDragOver += MusicFileRow_DragOver;
            row.PreviewDrop += MusicFileRow_Drop;
        }
        if (extra != null) { DockPanel.SetDock(extra, Dock.Right); row.Children.Add(extra); }
        row.Children.Add(b);
        MusicResults.Children.Add(row);
        MusicResultsScroll.Visibility = Visibility.Visible;
    }

    /// <summary>Local files are played by JarWin; an external browser player is paused first.</summary>
    private void PlayOwn(Action play)
    {
        if (_musicWeb?.CoreWebView2?.IsDocumentPlayingAudio == true) _ = _media.Pause("msedgewebview2.exe");
        try { play(); }
        catch (Exception ex)
        {
            Log.Write("music: play: " + ex.GetType().Name + ": " + ex.Message);
            MusicFailed();
        }
        _musicPlayedAt = DateTime.Now;
        _musicIdleTimer.Start();
        RefreshMusicButtons();
    }

    private void MusicFolder_Click(object sender, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Выберите папку с музыкой") };
        if (d.ShowDialog() != true) return;
        _settings.MusicFolder = d.FolderName;
        _settings.Save();
        _musicSubfolder = "";
        _ = SearchMusicAsync();
    }

    private void MusicStop_Click(object sender, RoutedEventArgs e)
    {
        _player.Close();
        CloseMusicSite();
    }

    // ------------------------------------------------------------------ the services' own sites

    private async Task OpenMusicSiteAsync(MusicPlayers.Player site, string url)
    {
        _musicSite = site;
        MediaService.WebPlayerName = site.Name;
        _musicPlayedAt = DateTime.Now;
        _musicStartUrl = url;
        if (_musicWeb != null)
        {
            _musicWeb.CoreWebView2?.Navigate(url);   // null: still starting, it goes to _musicStartUrl
            ShowMusicPart();
            return;
        }

        // the composition control draws inside the island's transparent window, inside the island
        var web = new WebView2CompositionControl { Visibility = Visibility.Hidden };
        _musicWeb = web;
        MusicWebNote.Visibility = Visibility.Visible;
        MusicWebHost.Children.Add(web);
        ShowMusicPart();
        _musicIdleTimer.Start();
        try
        {
            // test runs have a profile of their own: the user's sign-ins stay out of them
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicIsland", App.TestRun ? "WebView2MusicTest" : "WebView2Music");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            if (_musicWeb != web) return;   // closed meanwhile
            await web.EnsureCoreWebView2Async(env);
            if (_musicWeb != web) return;
            web.ZoomFactor = 0.8;   // more of the page in the island
            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) =>
            {
                if (e.PermissionKind is CoreWebView2PermissionKind.Microphone or CoreWebView2PermissionKind.Camera
                    or CoreWebView2PermissionKind.Geolocation or CoreWebView2PermissionKind.Notifications
                    or CoreWebView2PermissionKind.ClipboardRead) e.State = CoreWebView2PermissionState.Deny;
            };
            core.NavigationStarting += (_, e) =>
            {
                var u = e.Uri ?? "";
                if (!u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
            };
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;   // "open in the app": no, it plays here
            core.NewWindowRequested += (_, e) =>
            {
                var u = e.Uri ?? "";
                if (SafeShell.IsOnHost(u, MusicPlayers.Hosts) || u.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return;   // a sign-in pop-up
                e.Handled = true;
                SafeShell.OpenUrl(u);
            };
            core.IsDocumentPlayingAudioChanged += (_, _) => { if (core.IsDocumentPlayingAudio) _player.Pause(); };
            core.NavigationCompleted += (_, _) => { MusicWebNote.Visibility = Visibility.Collapsed; web.Visibility = Visibility.Visible; };
            core.ProcessFailed += (_, e) =>
            {
                Log.Write("music: web: " + e.ProcessFailedKind);
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited && _musicWeb == web) Dispatcher.BeginInvoke(CloseMusicSite);
            };
            core.Navigate(_musicStartUrl);
        }
        catch (Exception ex)
        {
            Log.Write("music: web: " + ex.GetType().Name + ": " + ex.Message);
            if (_musicWeb != web) return;
            CloseMusicSite();
            ShowToast("", L.T("Не удалось включить"), site.Name);
        }
    }

    /// <summary>Closes the site and its browser processes; the sign-in stays (cookies are on disk).</summary>
    private void CloseMusicSite()
    {
        var web = _musicWeb;
        _musicWeb = null;
        _musicSite = null;
        MediaService.WebPlayerName = "";
        try
        {
            if (web != null) { MusicWebHost.Children.Remove(web); web.Dispose(); }
        }
        catch (Exception ex) { Log.Write("music: dispose: " + ex.GetType().Name + ": " + ex.Message); }
        if (!_shutDown) ShowMusicPart();
    }

    /// <summary>Nothing has played for five minutes: free the memory. A site the user is looking at stays.</summary>
    private void ReleaseIdleMusic()
    {
        if (_player.Playing || _musicWeb?.CoreWebView2?.IsDocumentPlayingAudio == true || (_mode == Mode.Expanded && MusicWebHost.IsVisible))
        {
            _musicPlayedAt = DateTime.Now;
            return;
        }
        if (DateTime.Now - _musicPlayedAt < MusicIdle) return;
        _musicIdleTimer.Stop();
        _player.Close();
        CloseMusicSite();
    }

    private void ShutdownMusicPlayer()
    {
        _musicIdleTimer.Stop();
        _player.Close();
        Process? browser = null;
        try { if (_musicWeb?.CoreWebView2 is { } core) browser = Process.GetProcessById((int)core.BrowserProcessId); }
        catch (Exception ex) { Log.Write("music: shutdown: " + ex.GetType().Name); }
        CloseMusicSite();
        using (browser) browser?.WaitForExit(2500);   // let it write its cookies
    }
}
