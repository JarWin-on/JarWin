using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace JarWin.Atoll.Services;

/// <summary>
/// Captures only the desktop rectangle behind the island. StretchBlt intentionally omits
/// layered windows, so the transparent WPF host is not captured over itself.
/// The reduced-resolution image is then blurred by WPF and refracted near its rim.
/// </summary>
public static class DesktopGlassCapture
{
    private const int SrcCopy = 0x00CC0020;
    private const int Halftone = 4;

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(
        IntPtr dst, int x, int y, int width, int height,
        IntPtr src, int srcX, int srcY, int srcWidth, int srcHeight, int operation);

    public static BitmapSource Capture(Drawing.Rectangle screenRect, bool refract, double cornerRadius)
    {
        if (screenRect.Width <= 0 || screenRect.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(screenRect));

        // Half resolution is enough for a frosted surface and keeps the capture inexpensive.
        int width = Math.Max(1, screenRect.Width / 2);
        int height = Math.Max(1, screenRect.Height / 2);
        byte[] pixels = new byte[width * height * 4];

        using (var bitmap = new Drawing.Bitmap(width, height, Drawing.Imaging.PixelFormat.Format32bppRgb))
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
        {
            IntPtr destination = graphics.GetHdc();
            IntPtr desktop = GetDC(IntPtr.Zero);
            try
            {
                SetStretchBltMode(destination, Halftone);
                if (!StretchBlt(destination, 0, 0, width, height,
                        desktop, screenRect.Left, screenRect.Top, screenRect.Width, screenRect.Height, SrcCopy))
                    throw new InvalidOperationException("The desktop backdrop could not be captured.");
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, desktop);
                graphics.ReleaseHdc(destination);
            }

            var data = bitmap.LockBits(
                new Drawing.Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly,
                Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < height; y++)
                    Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * width * 4, width * 4);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        if (refract)
            RefractRim(pixels, width, height, cornerRadius / 2.0);

        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        source.Freeze();
        return source;
    }

    /// <summary>A subtle curved-lens bend with a restrained RGB fringe at the glass edge.</summary>
    private static void RefractRim(byte[] pixels, int width, int height, double radius)
    {
        byte[] source = (byte[])pixels.Clone();
        double cx = width / 2.0, cy = height / 2.0;
        double halfW = width / 2.0, halfH = height / 2.0;
        radius = Math.Clamp(radius, 1, Math.Min(halfW, halfH));
        double band = Math.Max(2, Math.Min(halfH * 0.42, radius * 1.2 + 3));
        double push = band * 0.9;

        for (int y = 0; y < height; y++)
        {
            double dy = y + 0.5 - cy;
            double qy = Math.Abs(dy) - (halfH - radius);
            for (int x = 0; x < width; x++)
            {
                double dx = x + 0.5 - cx;
                double qx = Math.Abs(dx) - (halfW - radius);
                double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
                double distance = Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - radius;
                if (distance >= 0) continue;

                double t = -distance / band;
                if (t >= 1) continue;

                double nx, ny;
                if (qx > 0 && qy > 0)
                {
                    double length = Math.Sqrt(qx * qx + qy * qy);
                    nx = Math.Sign(dx) * qx / length;
                    ny = Math.Sign(dy) * qy / length;
                }
                else if (qx > qy) { nx = Math.Sign(dx); ny = 0; }
                else { nx = 0; ny = Math.Sign(dy); }

                double factor = (1 - t) * (1 - t) * push;
                int index = (y * width + x) * 4;
                pixels[index + 2] = Sample(source, width, height, x + 0.5 - nx * factor * 1.12, y + 0.5 - ny * factor * 1.12, 2);
                pixels[index + 1] = Sample(source, width, height, x + 0.5 - nx * factor, y + 0.5 - ny * factor, 1);
                pixels[index] = Sample(source, width, height, x + 0.5 - nx * factor * 0.88, y + 0.5 - ny * factor * 0.88, 0);
            }
        }
    }

    private static byte Sample(byte[] pixels, int width, int height, double x, double y, int channel)
    {
        int px = Math.Clamp((int)x, 0, width - 1);
        int py = Math.Clamp((int)y, 0, height - 1);
        return pixels[(py * width + px) * 4 + channel];
    }
}
