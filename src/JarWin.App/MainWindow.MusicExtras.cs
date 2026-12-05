using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Music page extras: a wave that moves with the sound, repeat (for players that allow it through
/// Windows media controls) and a heart that keeps the tracks you like in JarWin's own favourites.
/// </summary>
public partial class MainWindow
{
    private double _wavePhase, _waveAmp;

    /// <summary>Called ~30 times a second while the music page is open.</summary>
    private void UpdateMusicWave(double dt)
    {
        double w = MusicWave.ActualWidth, h = MusicWave.Height;
        if (w < 10 || double.IsNaN(h)) return;
        bool playing = _lastMedia?.IsPlaying == true;
        double peak = playing ? Math.Min(1, (_demoMedia != null ? 0.35 + 0.25 * Math.Sin(_wavePhase * 1.7) : _audio.Peak) * 1.4) : 0;
        _waveAmp += ((playing ? 2 + peak * 9 : 0.6) - _waveAmp) * Math.Min(1, dt * 8);
        _wavePhase += dt * (playing ? 3.2 + peak * 5 : 0.8);

        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            double mid = h / 2;
            for (double x = 0; x <= w; x += 4)
            {
                double t = x / w;
                double edge = Math.Sin(t * Math.PI);                 // calm at both ends
                double y = mid + edge * _waveAmp * (Math.Sin(t * 13 + _wavePhase) * 0.65 + Math.Sin(t * 29 - _wavePhase * 1.4) * 0.35);
                if (x == 0) c.BeginFigure(new Point(x, y), false, false);
                else c.LineTo(new Point(x, y), true, true);
            }
        }
        g.Freeze();
        MusicWave.Data = g;
    }

    /// <summary>Repeat and heart follow the current track.</summary>
    private void RefreshMusicExtras()
    {
        var m = _lastMedia;
        bool hasTrack = m != null && (m.Title.Length > 0 || m.Artist.Length > 0);

        // players that let Windows change repeat (most browsers, AIMP…) get it directly; for the rest
        // (Spotify, Yandex Music…) JarWin repeats the track itself
        bool native = _demoMedia == null && _media.CanRepeat;
        var repeat = _demoMedia != null ? Windows.Media.MediaPlaybackAutoRepeatMode.List
                   : native ? _media.Repeat
                   : _ownRepeatKey != null ? Windows.Media.MediaPlaybackAutoRepeatMode.Track : Windows.Media.MediaPlaybackAutoRepeatMode.None;
        RepeatButton.Visibility = hasTrack ? Visibility.Visible : Visibility.Hidden;
        RepeatButton.Content = repeat == Windows.Media.MediaPlaybackAutoRepeatMode.Track ? "" : "";
        RepeatButton.Opacity = repeat is Windows.Media.MediaPlaybackAutoRepeatMode.List or Windows.Media.MediaPlaybackAutoRepeatMode.Track ? 1 : 0.45;
        RepeatButton.ToolTip = repeat switch
        {
            Windows.Media.MediaPlaybackAutoRepeatMode.List => L.T("Повтор: весь список"),
            Windows.Media.MediaPlaybackAutoRepeatMode.Track => L.T("Повтор: этот трек"),
            _ => L.T("Повтор выключен"),
        };

    }

    private static string TrackKey(MediaSnapshot m) => m.Artist.Length > 0 ? $"{m.Artist} — {m.Title}" : m.Title;

    // ---------------------------------------------------------------- JarWin's own "repeat this track"

    private string? _ownRepeatKey;           // the track being repeated, when the player can't do it itself
    private DateTime _ownRepeatActionAt;

    private void Repeat_Click(object sender, RoutedEventArgs e)
    {
        Kick(1.5);
        if (_demoMedia == null && _media.CanRepeat) { _ = _media.CycleRepeat(); return; }
        var m = _lastMedia;
        if (m == null) return;
        _ownRepeatKey = _ownRepeatKey == null ? TrackKey(m) : null;
        ShowToast(_ownRepeatKey != null ? "" : "", _ownRepeatKey != null ? L.T("Повтор: этот трек") : L.T("Повтор выключен"), _ownRepeatKey);
        RefreshMusicExtras();
    }

    /// <summary>~4 times a second: keep the repeated track playing.</summary>
    private void KeepRepeating()
    {
        var key = _ownRepeatKey;
        var m = _lastMedia;
        if (key == null || m == null || _demoMedia != null) return;
        if (DateTime.Now - _ownRepeatActionAt < TimeSpan.FromSeconds(2.5)) return;
        if (TrackKey(m) == key)
        {
            // just before the end: back to the start
            if (m.IsPlaying && m.Duration > TimeSpan.FromSeconds(5) && m.Duration - m.CurrentPosition < TimeSpan.FromSeconds(1.2))
            {
                _ownRepeatActionAt = DateTime.Now;
                _ = _media.Seek(TimeSpan.Zero);
            }
        }
        else if (m.IsPlaying && m.CurrentPosition < TimeSpan.FromSeconds(4))
        {
            // the player moved on anyway (it doesn't allow jumping back): one step back
            _ownRepeatActionAt = DateTime.Now;
            _ = _media.Previous();
        }
        else _ownRepeatKey = null;   // the user picked something else: repeat ends
    }


}
