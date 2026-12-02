namespace JarWin.Atoll.Services;

/// <summary>
/// CPU counterpart of the original Atoll liquid-glass rim refraction. Used only when the D3D pixel
/// shader cannot be compiled; it bends the captured image in the same rounded-rectangle lens band.
/// </summary>
public static class LiquidGlassRefraction
{
    private static byte[]? _pixels;

    public static byte[] Refract(byte[] source, int width, int height,
        double x0, double y0, double islandWidth, double islandHeight, double radius)
    {
        if (width < 1 || height < 1 || source.Length != checked(width * height * 4))
            throw new ArgumentException("The source must be a tightly packed 32-bit image.", nameof(source));

        if (_pixels == null || _pixels.Length != source.Length)
            _pixels = new byte[source.Length];

        byte[] destination = _pixels;
        Buffer.BlockCopy(source, 0, destination, 0, source.Length);

        double centerX = x0 + islandWidth / 2;
        double centerY = y0 + islandHeight / 2;
        double halfWidth = islandWidth / 2;
        double halfHeight = islandHeight / 2;
        radius = Math.Min(radius, Math.Min(halfWidth, halfHeight));
        double band = Math.Max(3, Math.Min(islandHeight * 0.42, radius * 1.2 + 3));
        double push = band * 0.9;

        int yStart = Math.Max(0, (int)Math.Floor(y0));
        int yEnd = Math.Min(height, (int)Math.Ceiling(y0 + islandHeight));
        int xStart = Math.Max(0, (int)x0);
        int xEnd = Math.Min(width, (int)Math.Ceiling(x0 + islandWidth));

        for (int y = yStart; y < yEnd; y++)
        {
            double py = y + 0.5;
            double dy = py - centerY;
            double qy = Math.Abs(dy) - (halfHeight - radius);

            for (int x = xStart; x < xEnd; x++)
            {
                double px = x + 0.5;
                double dx = px - centerX;
                double qx = Math.Abs(dx) - (halfWidth - radius);
                double ox = Math.Max(qx, 0);
                double oy = Math.Max(qy, 0);
                double distance = Math.Sqrt(ox * ox + oy * oy) +
                    Math.Min(Math.Max(qx, qy), 0) - radius;

                int index = (y * width + x) * 4;
                if (distance >= 0) continue;

                double t = -distance / band;
                double nx, ny;
                if (qx > 0 && qy > 0)
                {
                    double length = Math.Sqrt(qx * qx + qy * qy);
                    nx = Math.Sign(dx) * qx / length;
                    ny = Math.Sign(dy) * qy / length;
                }
                else if (qx > qy)
                {
                    nx = Math.Sign(dx);
                    ny = 0;
                }
                else
                {
                    nx = 0;
                    ny = Math.Sign(dy);
                }

                if (t < 1)
                {
                    double falloff = (1 - t) * (1 - t);
                    double offset = falloff * push;
                    destination[index + 2] = Sample(source, width, height, px - nx * offset * 1.12, py - ny * offset * 1.12, 2);
                    destination[index + 1] = Sample(source, width, height, px - nx * offset, py - ny * offset, 1);
                    destination[index] = Sample(source, width, height, px - nx * offset * 0.88, py - ny * offset * 0.88, 0);

                    int glow = (int)(falloff * 18);
                    destination[index] = (byte)Math.Min(255, destination[index] + glow);
                    destination[index + 1] = (byte)Math.Min(255, destination[index + 1] + glow);
                    destination[index + 2] = (byte)Math.Min(255, destination[index + 2] + glow);
                }

                int red = destination[index + 2];
                int green = destination[index + 1];
                int blue = destination[index];
                int gray = (red * 77 + green * 151 + blue * 28) >> 8;
                destination[index + 2] = Clamp(gray + (red - gray) * 5 / 4);
                destination[index + 1] = Clamp(gray + (green - gray) * 5 / 4);
                destination[index] = Clamp(gray + (blue - gray) * 5 / 4);
            }
        }

        return destination;
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private static byte Sample(byte[] source, int width, int height, double x, double y, int channel)
    {
        int ix = Math.Clamp((int)x, 0, width - 1);
        int iy = Math.Clamp((int)y, 0, height - 1);
        return source[(iy * width + ix) * 4 + channel];
    }
}
