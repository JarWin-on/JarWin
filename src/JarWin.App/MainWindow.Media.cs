using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>Music: now playing, app volume, equalizer and the liquid wave.</summary>
public partial class MainWindow
{
    private readonly MediaService _media = new();
    private readonly AudioService _audio = new();
    private MediaSnapshot? _lastMedia;
    private string _lastTrackKey = "";
    private bool _eqRunning;
    private bool _volumeUpdating;

    private async Task InitMediaAsync()
    {
        _media.Changed += () => Dispatcher.BeginInvoke(UpdateMediaUi);
        ArtRecord.Toggled += () => _ = _media.TogglePlayPause();
        SeekSlider.Format = v => _lastMedia is { } sm && sm.Duration > TimeSpan.Zero ? FormatTime(TimeSpan.FromSeconds(v * sm.Duration.TotalSeconds)) : "0:00";
        SeekSlider.Released += v =>
        {
            if (_lastMedia is not { } sm || sm.Duration <= TimeSpan.Zero) return;
            var to = TimeSpan.FromSeconds(sm.Duration.TotalSeconds * v);
            // pictures and tests: the demo song moves, the user's real player is left alone
            if (_demoMedia != null) { _demoMedia = _demoMedia with { Position = to, PositionUpdatedAt = DateTimeOffset.Now }; UpdateMediaUi(); return; }
            _ = _media.Seek(to);
        };
        // while the thumb is held, the time on the left is where the song will jump to
        SeekSlider.ValueChanged += (_, e) =>
        {
            if (!SeekSlider.IsDragging || _lastMedia is not { } sm || sm.Duration <= TimeSpan.Zero) return;
            var at = TimeSpan.FromSeconds(e.NewValue * sm.Duration.TotalSeconds);
            Elapsed.Text = FormatTime(at);
            Remaining.Text = "-" + FormatTime(sm.Duration - at);
        };
        Safely("music player", InitMusicPlayer);
        try { await _media.InitAsync(); } catch { /* media API unavailable */ }
        UpdateMediaUi();
    }

    private System.Windows.Media.Imaging.BitmapImage? _lastArt;
    private DateTime? _pausedSince;
    private static readonly TimeSpan PausedHideAfter = TimeSpan.FromMinutes(2);

    private bool PausedTooLong => _pausedSince is DateTime p && DateTime.Now - p > PausedHideAfter;

    private void UpdateMediaUi()
    {
        var m = _demoIdle ? null : _demoMedia ?? _media.Current;
        // a forgotten paused tab shouldn't sit on the island forever
        if (m != null && !m.IsPlaying)
        {
            _pausedSince ??= DateTime.Now;
            if (PausedTooLong) m = null;
        }
        else _pausedSince = null;
        bool wasPlaying = _lastMedia?.IsPlaying == true;
        _lastMedia = m;
        bool playing = m?.IsPlaying == true;
        bool hasTrack = m != null && (m.Title.Length > 0 || m.Artist.Length > 0);

        TrackTitle.Text = HomeTrack.Text = BarTitle.Text = hasTrack ? (m!.Title.Length > 0 ? m.Title : L.T("Без названия")) : L.T("Ничего не играет");
        TrackArtist.Text = HomeArtist.Text = BarArtist.Text = hasTrack ? m!.Artist : L.T("Включите музыку в любом плеере");
        TrackSource.Text = hasTrack ? m!.SourceApp : "";

        if (m?.Art != null)
        {
            var brush = new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };
            MiniArt.Background = HomeArt.Background = BarArt.Background = brush;
            HomeArtPlaceholder.Visibility = Visibility.Collapsed;
        }
        else
        {
            MiniArt.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ChipBg");
            HomeArt.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ChipBg");
            BarArt.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "ChipBg");
            HomeArtPlaceholder.Visibility = Visibility.Visible;
        }
        ArtRecord.SetCover(m?.Art);

        // equaliser, glow and character accents take the cover's colour
        if (!ReferenceEquals(m?.Art, _lastArt))
        {
            _lastArt = m?.Art;
            _albumColor = _lastArt != null ? DominantColor(_lastArt) : null;
            foreach (var bar in EqBars.Children.OfType<Rectangle>())
            {
                if (_albumColor is Color ac) bar.Fill = new SolidColorBrush(ac);
                else bar.SetResourceReference(Shape.FillProperty, "Accent");
            }
        }

        ArtRecord.SetPlaying(playing);
        TrackTitle.Playing = playing;
        MusicBars.SetPlaying(playing);
        PlayPauseButton.Content = HomePlay.Content = BarPlay.Content = playing ? "" : "";
        UpdateEyesVisibility();
        SetEqualizer(playing && !_gameFront);
        if (playing) StartRendering(); // liquid wave

        if (wasPlaying != playing)
        {
            Kick(2.5); // play / pause splashes
            if (_mode == Mode.Compact) MorphTo(TargetSize(Mode.Compact));
        }

        var key = hasTrack ? $"{m!.Artist}\n{m.Title}" : "";
        if (key != _lastTrackKey)
        {
            if (_lastTrackKey.Length > 0 && key.Length > 0)
            {
                Kick(3.5);
                Character.Cheer();
                PulseGlow(_albumColor ?? Color.FromRgb(0x30, 0xD1, 0x58));
            }
            _lastTrackKey = key;
            if (_mode == Mode.Expanded && TabMusic.IsChecked == true) RefreshVolume();
        }

        RefreshMusicExtras();
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        var m = _lastMedia;
        if (m == null || m.Duration <= TimeSpan.Zero)
        {
            if (!SeekSlider.IsDragging) SeekSlider.Value = 0;
            ArtRecord.SetProgress(0);
            Elapsed.Text = "0:00";
            Remaining.Text = "-0:00";
            return;
        }
        var pos = m.CurrentPosition;
        double frac = pos.TotalSeconds / m.Duration.TotalSeconds;
        ArtRecord.SetProgress(frac);
        if (SeekSlider.IsDragging) return;   // the thumb is held: the times show where the song will jump to
        SeekSlider.Value = Math.Clamp(frac, 0, 1);
        Elapsed.Text = FormatTime(pos);
        Remaining.Text = "-" + FormatTime(m.Duration - pos);
    }

    private static string FormatTime(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    private void SetEqualizer(bool on)
    {
        if (on == _eqRunning) return;
        _eqRunning = on;
        foreach (var bar in EqBars.Children.OfType<Rectangle>())
        {
            var scale = (ScaleTransform)bar.RenderTransform;
            if (on)
            {
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                    Slow(new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(_rng.Next(280, 560)))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase(),
                    }, 30));
            }
            else
            {
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleY = 0.4;
            }
        }
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => _ = _media.TogglePlayPause();
    private void Next_Click(object sender, RoutedEventArgs e) => _ = _media.Next();
    private void Prev_Click(object sender, RoutedEventArgs e) => _ = _media.Previous();

    private void HomeMusic_Click(object sender, MouseButtonEventArgs e)
    {
        if (_justDragged) return;
        MusicPage.Visibility = MusicPage.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (MusicPage.Visibility == Visibility.Visible) RefreshVolume();
        Remeasure();
    }

    // ------------------------------------------------------------------ volume

    private void RefreshVolume()
    {
        var app = _lastMedia?.AppId ?? "";
        var (vol, perApp) = _audio.GetVolume(app);
        _volumeUpdating = true;
        VolumeSlider.Value = vol;
        _volumeUpdating = false;
        VolumeLabel.Text = perApp && _lastMedia != null
            ? $"{_lastMedia.SourceApp} · {Math.Round(vol * 100)}%"
            : L.F("Общая · {0}%", Math.Round(vol * 100));
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_volumeUpdating || !IsLoaded) return;
        var app = _lastMedia?.AppId ?? "";
        _audio.SetVolume(app, (float)e.NewValue);
        var (_, perApp) = _audio.GetVolume(app);
        VolumeLabel.Text = (perApp && _lastMedia != null ? _lastMedia.SourceApp : L.T("Общая")) + $" · {Math.Round(e.NewValue * 100)}%";
    }


}
