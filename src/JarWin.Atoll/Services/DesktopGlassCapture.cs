using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace JarWin.Atoll.Services;

/// <summary>
/// Async desktop capture for the adapted Atoll Frost pipeline.
/// Magnification runs on its dedicated dispatcher; GDI is the bounded-time fallback.
/// </summary>
public static class DesktopGlassCapture
{
    private static readonly object CaptureLock = new();
    private static byte[]? _magnifierBuffer;
    private static byte[]? _gdiBuffer;
    private static ulong _lastHash;
    private static BitmapSource? _lastBitmap;

    public static bool LastFrameChanged { get; private set; }

    public static async Task<BitmapSource> CaptureAsync(IntPtr excludeWindow, Drawing.Rectangle screenRect)
    {
        if (screenRect.Width <= 0 || screenRect.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(screenRect));

        int width = Math.Max(1, screenRect.Width / 2);
        int height = Math.Max(1, screenRect.Height / 2);
        int required = checked(width * height * 4);

        byte[]? pixels = null;
        byte[] magnifierBuffer;
        lock (CaptureLock)
        {
            if (_magnifierBuffer == null || _magnifierBuffer.Length != required)
                _magnifierBuffer = new byte[required];
            magnifierBuffer = _magnifierBuffer;
        }

        if (excludeWindow != IntPtr.Zero)
        {
            Task<byte[]?> magnifierTask = MagCapture.CaptureAsync(
                excludeWindow, screenRect, width, height, magnifierBuffer);
            try
            {
                pixels = await magnifierTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // A late Magnification callback must not race the GDI fallback's reusable buffer.
                lock (CaptureLock)
                {
                    if (ReferenceEquals(_magnifierBuffer, magnifierBuffer))
                        _magnifierBuffer = null;
                }
                _ = magnifierTask.ContinueWith(t => _ = t.Exception,
                    TaskContinuationOptions.OnlyOnFaulted);
            }
            catch
            {
                _ = magnifierTask.ContinueWith(t => _ = t.Exception,
                    TaskContinuationOptions.OnlyOnFaulted);
            }
        }

        if (pixels == null)
        {
            byte[]? gdiBuffer;
            lock (CaptureLock)
            {
                if (_gdiBuffer == null || _gdiBuffer.Length != required)
                    _gdiBuffer = new byte[required];
                gdiBuffer = _gdiBuffer;
            }

            pixels = await Task.Run(() =>
                CaptureService.CaptureSmall(screenRect, width, height, gdiBuffer)).ConfigureAwait(false);

            if (pixels == null)
                throw new InvalidOperationException("Neither Magnification API nor GDI could capture the desktop backdrop.");

            lock (CaptureLock) _gdiBuffer = pixels;
        }
        else
        {
            lock (CaptureLock) _magnifierBuffer = pixels;
        }

        lock (CaptureLock)
        {
            ulong hash = 14695981039346656037UL;
            foreach (byte value in pixels)
            {
                hash ^= value;
                hash *= 1099511628211UL;
            }

            if (_lastBitmap != null && _lastBitmap.PixelWidth == width && _lastBitmap.PixelHeight == height && hash == _lastHash)
            {
                LastFrameChanged = false;
                return _lastBitmap;
            }

            var source = BitmapSource.Create(
                width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
            source.Freeze();
            _lastHash = hash;
            _lastBitmap = source;
            LastFrameChanged = true;
            return source;
        }
    }

    public static void Dispose()
    {
        lock (CaptureLock)
        {
            _magnifierBuffer = null;
            _gdiBuffer = null;
            _lastHash = 0;
            _lastBitmap = null;
            LastFrameChanged = false;
            CaptureService.Dispose();
        }
    }
}
