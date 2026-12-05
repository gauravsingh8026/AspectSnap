using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AspectSnap.Services;

public static class PixelateHelper
{
    public static BitmapSource CreatePixelatedRegion(BitmapSource source, Int32Rect region, int blockSize = 12)
    {
        int x = Math.Clamp(region.X, 0, Math.Max(0, source.PixelWidth - 1));
        int y = Math.Clamp(region.Y, 0, Math.Max(0, source.PixelHeight - 1));
        int w = Math.Clamp(region.Width, 1, source.PixelWidth - x);
        int h = Math.Clamp(region.Height, 1, source.PixelHeight - y);

        var formatted = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        int stride = w * 4;
        byte[] pixels = new byte[h * stride];
        formatted.CopyPixels(new Int32Rect(x, y, w, h), pixels, stride, 0);

        int step = Math.Max(4, blockSize);
        for (int by = 0; by < h; by += step)
        {
            int bh = Math.Min(step, h - by);
            for (int bx = 0; bx < w; bx += step)
            {
                int bw = Math.Min(step, w - bx);
                long sumB = 0, sumG = 0, sumR = 0, sumA = 0;
                int count = bw * bh;

                for (int py = by; py < by + bh; py++)
                {
                    int rowOffset = py * stride;
                    for (int px = bx; px < bx + bw; px++)
                    {
                        int idx = rowOffset + px * 4;
                        sumB += pixels[idx];
                        sumG += pixels[idx + 1];
                        sumR += pixels[idx + 2];
                        sumA += pixels[idx + 3];
                    }
                }

                byte avgB = (byte)(sumB / count);
                byte avgG = (byte)(sumG / count);
                byte avgR = (byte)(sumR / count);
                byte avgA = (byte)(sumA / count);

                for (int py = by; py < by + bh; py++)
                {
                    int rowOffset = py * stride;
                    for (int px = bx; px < bx + bw; px++)
                    {
                        int idx = rowOffset + px * 4;
                        pixels[idx] = avgB;
                        pixels[idx + 1] = avgG;
                        pixels[idx + 2] = avgR;
                        pixels[idx + 3] = avgA;
                    }
                }
            }
        }

        var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }
}
