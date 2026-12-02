using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace JarWin.Atoll.Services;

/// <summary>
/// Reduced-resolution desktop capture used by the glass subsystem.
/// The bitmap is reused between frames, and access is serialized because GDI bitmaps are not thread-safe.
/// This follows the original Atoll CaptureService.CaptureSmall implementation.
/// </summary>
public static class CaptureService
{
    private const int SrcCopy = 0x00CC0020;
    private const int Halftone = 4;

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern int SetStretchBltMode(IntPtr dc, int mode);

    [DllImport("gdi32.dll")]
    private static extern bool StretchBlt(
        IntPtr destination, int x, int y, int width, int height,
        IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight,
        int operation);

    private static readonly object SmallLock = new();
    private static Bitmap? _small;

    /// <summary>
    /// Captures a screen rectangle into a reusable, reduced-resolution BGRA-compatible 32-bit buffer.
    /// Returns null for invalid dimensions or when GDI cannot capture the requested rectangle.
    /// The caller owns the returned byte array.
    /// </summary>
    public static byte[]? CaptureSmall(Rectangle screenRect, int width, int height, byte[]? buffer = null)
    {
        if (width < 1 || height < 1 || screenRect.Width < 1 || screenRect.Height < 1)
            return null;

        lock (SmallLock)
        {
            if (_small == null || _small.Width != width || _small.Height != height)
            {
                _small?.Dispose();
                _small = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            }

            using (var graphics = Graphics.FromImage(_small))
            {
                IntPtr destination = graphics.GetHdc();
                IntPtr desktop = GetDC(IntPtr.Zero);
                try
                {
                    SetStretchBltMode(destination, Halftone);
                    if (!StretchBlt(destination, 0, 0, width, height,
                            desktop, screenRect.Left, screenRect.Top, screenRect.Width, screenRect.Height, SrcCopy))
                        return null;
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, desktop);
                    graphics.ReleaseHdc(destination);
                }
            }

            if (buffer == null || buffer.Length != width * height * 4)
                buffer = new byte[width * height * 4];

            BitmapData data = _small.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < height; y++)
                    Marshal.Copy(data.Scan0 + y * data.Stride, buffer, y * width * 4, width * 4);
            }
            finally
            {
                _small.UnlockBits(data);
            }

            return buffer;
        }
    }

    /// <summary>Releases the reusable GDI bitmap when the application shuts down.</summary>
    public static void Dispose()
    {
        lock (SmallLock)
        {
            _small?.Dispose();
            _small = null;
        }
    }
}
