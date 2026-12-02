using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace JarWin.Atoll.Services;

/// <summary>
/// Captures a desktop rectangle with the original Atoll Magnification API path and a GDI fallback,
/// then creates a frozen, reduced-resolution WPF bitmap for the Frost pipeline.
/// </summary>
public static class DesktopGlassCapture
{
    private static readonly object CaptureLock = new();
    private static byte[]? _captureBuffer;

    public static BitmapSource Capture(IntPtr excludeWindow, Drawing.Rectangle screenRect)
    {
        if (screenRect.Width <= 0 || screenRect.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(screenRect));

        int width = Math.Max(1, screenRect.Width / 2);
        int height = Math.Max(1, screenRect.Height / 2);

        lock (CaptureLock)
        {
            // Prefer Magnification: unlike display-affinity exclusion, this removes only the island
            // from the picture used by the lens while keeping it available to screenshots/recordings.
            byte[]? pixels = excludeWindow != IntPtr.Zero
                ? MagCapture.Capture(excludeWindow, screenRect, width, height, _captureBuffer)
                : null;

            // Some Windows builds do not deliver a Magnification callback. Keep a working backdrop
            // through the original Atoll reusable GDI capture service in that case.
            if (pixels == null)
                pixels = CaptureService.CaptureSmall(screenRect, width, height, _captureBuffer);

            if (pixels == null)
                throw new InvalidOperationException("Neither Magnification API nor GDI could capture the desktop backdrop.");

            _captureBuffer = pixels;
            var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
            source.Freeze();
            return source;
        }
    }

    public static void Dispose()
    {
        lock (CaptureLock)
        {
            _captureBuffer = null;
        }
    }
}
