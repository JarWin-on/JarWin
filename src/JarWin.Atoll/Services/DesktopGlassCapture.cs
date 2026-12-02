using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace JarWin.Atoll.Services;

/// <summary>
/// Converts the reusable Atoll-style reduced-resolution desktop capture into a frozen WPF bitmap.
/// The existing rim treatment is retained until the original dual-image shader pipeline is integrated.
/// </summary>
public static class DesktopGlassCapture
{
    private static readonly object CaptureLock = new();
    private static byte[]? _captureBuffer;

    public static BitmapSource Capture(IntPtr excludeWindow, Drawing.Rectangle screenRect, bool refract, double cornerRadius)
    {
        if (screenRect.Width <= 0 || screenRect.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(screenRect));

        int width = Math.Max(1, screenRect.Width / 2);
        int height = Math.Max(1, screenRect.Height / 2);
        lock (CaptureLock)
        {
            // Prefer the original Atoll Magnification API path: it excludes only the island from the
            // captured image, so the island remains visible to normal screenshots and recordings.
            byte[]? pixels = excludeWindow != IntPtr.Zero
                ? MagCapture.Capture(excludeWindow, screenRect, width, height, _captureBuffer)
                : null;

            // Some Windows builds or graphics drivers do not deliver Magnification callbacks.
            // Retain a deterministic GDI fallback rather than making the entire glass surface disappear.
            if (pixels == null)
                pixels = CaptureService.CaptureSmall(screenRect, width, height, _captureBuffer);

            if (pixels == null)
                throw new InvalidOperationException("Neither Magnification API nor GDI could capture the desktop backdrop.");
            _captureBuffer = pixels;

            if (refract)
                RefractRim(pixels, width, height, cornerRadius / 2.0);

            var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
            source.Freeze();
            return source;
        }
    }

    /// <summary>
    /// Transitional compatibility effect. It remains isolated here and is not considered the original
    /// Atoll liquid-glass shader; it will be retired when the original FrostLens pipeline is wired in.
    /// </summary>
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
