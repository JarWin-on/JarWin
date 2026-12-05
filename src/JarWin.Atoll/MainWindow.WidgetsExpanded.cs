using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>The big, opened views of the widgets (a click on a widget on the desktop opens it).</summary>
public partial class MainWindow
{
    private Action BuildExpanded(string id, Grid body, Border wash) => id switch
    {
        "music" => MusicBig(body, wash),
        "calendar" or "month" => MonthWidget(body, big: true),        "system" => SystemBig(body),
        "top" => TopWidget(body, 10),        "worldclock" => WorldClockBig(body),
        "photos" => PhotosWidget(body, wash, big: true),        _ => BuildWidget(id, body, wash),
    };

    /// <summary>Puts several parts under each other, each in its own grid; refreshes them all.</summary>
    private static (StackPanel Stack, Func<double, Grid> Part) Parts()
    {
        var stack = new StackPanel();
        return (stack, h => { var g = new Grid { Height = h, Margin = new Thickness(0, 0, 0, 12) }; stack.Children.Add(g); return g; });
    }

    // ------------------------------------------------------------------ music

    private Action MusicBig(Grid body, Border wash)
    {
        LightText(body);
        var art = new Border { Width = 132, Height = 132, CornerRadius = new CornerRadius(18), Background = Solid(0xFF, 0xFF, 0xFF, 0x26),
                               Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = 0.45 } };
        var app = W("", 11, FontWeights.SemiBold, Dim);
        var title = W("", 19, FontWeights.SemiBold); title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 52;
        var artist = W("", 14, null, Dim);
        var info = new StackPanel { Margin = new Thickness(16, 6, 30, 0), VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(app); info.Children.Add(title); info.Children.Add(artist);
        var head = new DockPanel(); DockPanel.SetDock(art, Dock.Left); head.Children.Add(art); head.Children.Add(info);

        // the progress bar: click to jump there
        var (track, fill) = Bar(5, Brushes.White);
        track.Cursor = Cursors.Hand; track.Background = Brushes.Transparent; track.Margin = new Thickness(0, 12, 0, 0);
        var seekKnob = GlassKnob(track, fill, 5);
        // drag (or click) to seek: the knob turns to glass while held, the time jumps on release
        track.MouseLeftButtonDown += (_, e) => { e.Handled = true; track.CaptureMouse(); seekKnob(true); fill.Width = Math.Clamp(e.GetPosition(track).X, 0, track.ActualWidth); };
        track.MouseMove += (_, e) => { if (track.IsMouseCaptured) fill.Width = Math.Clamp(e.GetPosition(track).X, 0, track.ActualWidth); };
        track.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!track.IsMouseCaptured) return;
            track.ReleaseMouseCapture(); seekKnob(false);
            if (_lastMedia?.Duration is { } d && d > TimeSpan.Zero && track.ActualWidth > 0) _ = _media.Seek(d * Math.Clamp(e.GetPosition(track).X / track.ActualWidth, 0, 1));
        };
        var pos = W("0:00", 11, null, Dim); var len = W("", 11, null, Dim);
        var times = new DockPanel { Margin = new Thickness(0, 5, 0, 0) }; DockPanel.SetDock(len, Dock.Right); times.Children.Add(len); times.Children.Add(pos);

        var playIcon = Glyph("", 22);
        // the three playback controls share one glass capsule
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var prev = WKey(Glyph("\uE892", 18), Brushes.Transparent, null, () => _ = _media.Previous(), 52, 52, name: L.T("Предыдущий трек"));
        var play = WKey(playIcon, Solid(0xFF, 0xFF, 0xFF, 0x30), null, () => _ = _media.TogglePlayPause(), 60, 52, 26, name: L.T("Пауза или воспроизведение"));
        var next = WKey(Glyph("\uE893", 18), Brushes.Transparent, null, () => _ = _media.Next(), 52, 52, name: L.T("Следующий трек"));
        play.Margin = new Thickness(10, 0, 10, 0);
        row.Children.Add(prev); row.Children.Add(play); row.Children.Add(next);
        var controls = GlassGroup(row, 32);
        controls.HorizontalAlignment = HorizontalAlignment.Center; controls.Margin = new Thickness(0, 8, 0, 0);

        // the volume of the playing app (or of the speakers)
        var (vtrack, vfill) = Bar(5, Brushes.White);
        vtrack.Cursor = Cursors.Hand; vtrack.Background = Brushes.Transparent;
        float demoVol = 0.7f;
        void SetVol(MouseEventArgs e)
        {
            float v = (float)Math.Clamp(e.GetPosition(vtrack).X / Math.Max(1, vtrack.ActualWidth), 0, 1);
            if (Settings.ReadOnly) demoVol = v; else _audio.SetVolume(_lastMedia?.AppId ?? "", v);
            vfill.Width = vtrack.ActualWidth * v;
        }
        var volKnob = GlassKnob(vtrack, vfill, 5);
        vtrack.MouseLeftButtonDown += (_, e) => { e.Handled = true; vtrack.CaptureMouse(); volKnob(true); SetVol(e); };
        vtrack.MouseMove += (_, e) => { if (vtrack.IsMouseCaptured) SetVol(e); };
        vtrack.MouseLeftButtonUp += (_, e) => { e.Handled = true; vtrack.ReleaseMouseCapture(); volKnob(false); };
        var lo = Glyph("", 12, Dim); lo.Margin = new Thickness(0, 0, 10, 0);
        var hi = Glyph("", 14, Dim); hi.Margin = new Thickness(10, 0, 0, 0);
        var vol = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(lo, Dock.Left); DockPanel.SetDock(hi, Dock.Right);
        vol.Children.Add(lo); vol.Children.Add(hi); vol.Children.Add(vtrack);

        var stack = new StackPanel(); stack.Children.Add(head); stack.Children.Add(track); stack.Children.Add(times); stack.Children.Add(controls); stack.Children.Add(vol);
        body.Children.Add(stack);
        object? shownArt = "none";
        return () =>
        {
            var m = _lastMedia;
            title.Text = m?.Title is { Length: > 0 } t ? t : L.T("Ничего не играет");
            artist.Text = m?.Artist ?? "";
            app.Text = (m?.SourceApp ?? "").ToUpperInvariant();
            if (!ReferenceEquals(shownArt, m?.Art))
            {
                shownArt = m?.Art;
                art.Background = m?.Art != null ? new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill } : Solid(0xFF, 0xFF, 0xFF, 0x26);
                wash.Background = m?.Art != null ? new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill, Opacity = 0.7 } : new LinearGradientBrush(Color.FromArgb(0x70, 0xFF, 0x37, 0x5F), Color.FromArgb(0x40, 0xBF, 0x5A, 0xF2), 45);
                wash.Effect = m?.Art != null ? new BlurEffect { Radius = 60 } : null;
            }
            playIcon.Text = m?.IsPlaying == true ? "" : "";
            var d = m?.Duration ?? TimeSpan.Zero; var p = m?.CurrentPosition ?? TimeSpan.Zero;
            if (d > TimeSpan.Zero && p > d) p = d;
            pos.Text = $"{(int)p.TotalMinutes}:{p.Seconds:00}"; len.Text = d > TimeSpan.Zero ? $"-{(int)(d - p).TotalMinutes}:{(d - p).Seconds:00}" : "";
            if (!track.IsMouseCaptured) fill.Width = d > TimeSpan.Zero && track.ActualWidth > 0 ? track.ActualWidth * Math.Clamp(p / d, 0, 1) : 0;
            if (!vtrack.IsMouseCaptured && vtrack.ActualWidth > 0)
                vfill.Width = vtrack.ActualWidth * (Settings.ReadOnly ? demoVol : Math.Clamp(_audio.GetVolume(m?.AppId ?? "").Volume, 0, 1));
        };
    }

    // ------------------------------------------------------------------ system, world clock

    private Action SystemBig(Grid body)
    {
        var (stack, part) = Parts();
        var rings = SystemWidget(part(124));
        var info = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Add(info);
        var top = TopWidget(part(150), 4);
        body.Children.Add(stack);
        TextBlock Line(string label)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            s.Children.Add(W(label, 12, FontWeights.SemiBold, Dim));
            var v = W("", 14, FontWeights.SemiBold); s.Children.Add(v);
            info.Children.Add(s);
            return v;
        }
        var gpu = Line(L.T("Видеокарта")); var ram = Line(L.T("Память")); var net = Line(L.T("Сеть")); var up = Line(L.T("Без перезагрузки"));
        return () =>
        {
            rings(); top();
            var st = _stats.Last;
            gpu.Text = st?.GpuName is { Length: > 0 } g ? g : "—";
            ram.Text = st == null ? "—" : L.F("{0:0.0} из {1:0} ГБ", st.RamUsedGb, st.RamTotalGb);
            net.Text = "↓ " + Bytes(_netDown) + "/s  ↑ " + Bytes(_netUp) + "/s";
            var t = TimeSpan.FromMilliseconds(Environment.TickCount64);
            up.Text = t.TotalDays >= 1 ? L.F("{0} д {1} ч", (int)t.TotalDays, t.Hours) : L.F("{0} ч {1} мин", t.Hours, t.Minutes);
        };
    }

    /// <summary>Cities the world clock can show (names are translated where shown).</summary>
    private static readonly (string Name, string Zone)[] AllCities =
    [
        ("Нью-Йорк", "Eastern Standard Time"), ("Лос-Анджелес", "Pacific Standard Time"), ("Лондон", "GMT Standard Time"), ("Париж", "Romance Standard Time"),
        ("Берлин", "W. Europe Standard Time"), ("Москва", "Russian Standard Time"), ("Киев", "FLE Standard Time"), ("Стамбул", "Turkey Standard Time"),
        ("Дубай", "Arabian Standard Time"), ("Дели", "India Standard Time"), ("Пекин", "China Standard Time"), ("Сингапур", "Singapore Standard Time"),
        ("Токио", "Tokyo Standard Time"), ("Сидней", "AUS Eastern Standard Time"),
    ];

    private IEnumerable<(string Name, string Zone)> ChosenCities()
    {
        var chosen = _settings.WorldCities.Select(n => AllCities.FirstOrDefault(c => c.Name == n)).Where(c => c.Name != null).ToList();
        return chosen.Count > 0 ? chosen : AllCities.Take(3);
    }

    private Action WorldClockBig(Grid body)
    {
        var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var s = new StackPanel(); s.Children.Add(Caption("", L.T("Мировое время"), Solid(0xFF, 0x9F, 0x0A))); s.Children.Add(list);
        body.Children.Add(s);
        var rows = new List<(TextBlock Time, TextBlock Diff, TextBlock Dn, TimeZoneInfo? Zone)>();
        foreach (var (name, zone) in ChosenCities().Take(6))
        {
            TimeZoneInfo? tz = null;
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(zone); } catch { /* unknown time zone: local time */ }
            var time = W("", 30, FontWeights.Light, null, big: true); DockPanel.SetDock(time, Dock.Right);
            var dn = Glyph("", 13, Dim); dn.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(dn, Dock.Left);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var diff = W("", 11.5, null, Dim);
            left.Children.Add(W(L.T(name), 15, FontWeights.SemiBold)); left.Children.Add(diff);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(time); row.Children.Add(dn); row.Children.Add(left);
            list.Children.Add(row);
            rows.Add((time, diff, dn, tz));
        }
        return () =>
        {
            var now = DateTime.Now;
            foreach (var (time, diff, dn, tz) in rows)
            {
                if (tz == null) { time.Text = "—"; continue; }
                var t = TimeZoneInfo.ConvertTime(now, tz);
                time.Text = t.ToString("HH:mm");
                int h = (int)Math.Round((t - now).TotalHours);
                diff.Text = (t.Date > now.Date ? L.T("Завтра") : t.Date < now.Date ? L.T("Вчера") : L.T("Сегодня")) + (h == 0 ? "" : $", {(h > 0 ? "+" : "")}{h} {L.T("ч")}");
                dn.Text = t.Hour is >= 6 and < 20 ? "" : "";
            }
        };
    }
}
