using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace AspectSnap.Services;

public sealed record CaptureResult(
    int Width,
    int Height,
    string? SavedFilePath,
    bool CopiedToClipboard,
    BitmapSource PreviewImage);

public static class ScreenCaptureService
{
    public static CaptureResult CaptureRegion(
        int physicalX,
        int physicalY,
        int physicalWidth,
        int physicalHeight,
        bool copyToClipboard,
        bool autoSave,
        string saveDirectory,
        string ratioLabel)
    {
        if (physicalWidth <= 0 || physicalHeight <= 0)
        {
            throw new ArgumentException("Capture region must have positive width and height.");
        }

        using var bitmap = new Bitmap(physicalWidth, physicalHeight, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(
                physicalX,
                physicalY,
                0,
                0,
                new System.Drawing.Size(physicalWidth, physicalHeight),
                CopyPixelOperation.SourceCopy);
        }

        BitmapSource bitmapSource = ToBitmapSource(bitmap);

        bool copied = false;
        if (copyToClipboard)
        {
            System.Windows.Clipboard.SetImage(bitmapSource);
            copied = true;
        }

        string? savedPath = null;
        if (autoSave)
        {
            Directory.CreateDirectory(saveDirectory);
            string safeRatio = ratioLabel.Replace(':', 'x');
            string fileName = $"AspectSnap_{safeRatio}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
            savedPath = Path.Combine(saveDirectory, fileName);
            bitmap.Save(savedPath, ImageFormat.Png);
        }

        return new CaptureResult(physicalWidth, physicalHeight, savedPath, copied, bitmapSource);
    }

    public static void SaveBitmapSourceAsPng(BitmapSource image, string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(filePath);
        encoder.Save(stream);
    }

    private static BitmapSource ToBitmapSource(Bitmap bitmap)
    {
        IntPtr hBitmap = bitmap.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            Win32Interop.DeleteObject(hBitmap);
        }
    }
}
