using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Views;

/// <summary>
/// JarWin's friendly robot mark, drawn in code so it stays sharp at every size.
/// The eyes follow the pointer and blink during the intro animation.
/// </summary>
public static class BrandArt
{
    public static readonly Color Ink = Color.FromRgb(0x09, 0x0B, 0x10);
    public static readonly Color Accent = Color.FromRgb(0x20, 0xD9, 0xE8);
    public static readonly Color Orange = Color.FromRgb(0xFF, 0x8A, 0x5B);
    public static readonly Color Pink = Color.FromRgb(0xF0, 0x4E, 0x98);
    public static readonly Color Violet = Color.FromRgb(0x6D, 0x3B, 0xF5);
    public static readonly Color Deep = Color.FromRgb(0x17, 0x12, 0x3D);

    private static Geometry Squircle(Rect r)
    {
        double k = r.Width * 0.5, n = 5.0;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            for (int i = 0; i <= 160; i++)
            {
                double a = i / 160.0 * Math.PI * 2;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                double x = Math.Sign(ca) * Math.Pow(Math.Abs(ca), 2 / n) * k;
                double y = Math.Sign(sa) * Math.Pow(Math.Abs(sa), 2 / n) * k;
                var p = new Point(r.X + k + x, r.Y + r.Height / 2 + y * r.Height / r.Width);
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
            }
        }
        g.Freeze();
        return g;
    }

    /// <param name="expand">0 = resting face, 1 = a subtle lively stretch.</param>
    /// <param name="blink">0 = open eyes, 1 = blink.</param>
    /// <param name="lookX">-1 … 1: horizontal direction of the robot's gaze.</param>
    public static void DrawIcon(DrawingContext dc, Rect r, double expand = 0, double blink = 0, double lookX = -0.6)
    {
        double s = r.Width;
        bool tiny = s < 40;
        double e = Math.Clamp(expand, 0, 1);
        double b = Math.Clamp(blink, 0, 1);
        var tile = Squircle(r);

        var bg = new LinearGradientBrush(Color.FromRgb(0x20, 0x26, 0x32), Ink, 90);
        bg.Freeze();
        dc.DrawGeometry(bg, null, tile);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x55, Accent.R, Accent.G, Accent.B)), Math.Max(0.7, s * 0.012)), tile);

        var cyan = new SolidColorBrush(Accent);
        cyan.Freeze();
        var faceFill = new SolidColorBrush(Color.FromRgb(0x17, 0x1A, 0x22));
        faceFill.Freeze();

        double cx = r.X + s / 2;
        double headW = s * (tiny ? 0.66 : 0.62) * (1 + 0.035 * e);
        double headH = s * (tiny ? 0.56 : 0.54);
        var head = new Rect(cx - headW / 2, r.Y + s * 0.28, headW, headH);

        // antenna and its glowing tip
        double antennaTop = r.Y + s * 0.13;
        dc.DrawLine(new Pen(cyan, Math.Max(1.2, s * 0.035)), new Point(cx, head.Top + s * 0.01), new Point(cx, antennaTop + s * 0.07));
        dc.DrawEllipse(cyan, null, new Point(cx, antennaTop + s * 0.025), s * 0.045, s * 0.045);

        // small side modules
        double earW = s * 0.075, earH = s * 0.19;
        dc.DrawRoundedRectangle(cyan, null, new Rect(head.Left - earW * 0.48, head.Top + headH * 0.37, earW, earH), earW / 2, earW / 2);
        dc.DrawRoundedRectangle(cyan, null, new Rect(head.Right - earW * 0.52, head.Top + headH * 0.37, earW, earH), earW / 2, earW / 2);

        dc.DrawRoundedRectangle(faceFill, new Pen(cyan, Math.Max(1.1, s * 0.028)), head, s * 0.16, s * 0.16);

        // eyes track the pointer; blinking compresses them without changing their position
        double eyeX = headW * 0.22;
        double eyeY = head.Top + headH * 0.39;
        double gaze = Math.Clamp(lookX, -1, 1) * s * 0.012;
        double eyeRX = s * (tiny ? 0.055 : 0.052);
        double eyeRY = Math.Max(s * 0.009, s * 0.052 * (1 - 0.92 * b));
        dc.DrawEllipse(cyan, null, new Point(cx - eyeX + gaze, eyeY), eyeRX, eyeRY);
        dc.DrawEllipse(cyan, null, new Point(cx + eyeX + gaze, eyeY), eyeRX, eyeRY);

        // calm, friendly status display
        var mouth = new Rect(cx - headW * 0.22, head.Top + headH * 0.69, headW * 0.44, s * 0.075);
        dc.DrawRoundedRectangle(null, new Pen(cyan, Math.Max(1, s * 0.018)), mouth, mouth.Height / 2, mouth.Height / 2);
        dc.DrawRoundedRectangle(cyan, null, new Rect(mouth.X + mouth.Width * 0.24, mouth.Y + mouth.Height * 0.34, mouth.Width * 0.52, Math.Max(1, mouth.Height * 0.28)), mouth.Height / 4, mouth.Height / 4);
    }
}
