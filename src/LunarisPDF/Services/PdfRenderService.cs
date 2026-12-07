using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Docnet.Core;
using Docnet.Core.Models;
using LunarisPDF.Models;

namespace LunarisPDF.Services;

public sealed class PdfRenderService
{
    public int GetPageCount(string filePath)
    {
        using var reader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(1080, 1920));
        return reader.GetPageCount();
    }

    public BitmapSource RenderPage(string filePath, int pageIndexZeroBased, double zoom, ReadingMode mode)
    {
        int baseWidth = Math.Clamp((int)(1100 * zoom), 400, 3600);
        int baseHeight = Math.Clamp((int)(1550 * zoom), 500, 4800);

        using var docReader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(baseWidth, baseHeight));
        using var pageReader = docReader.GetPageReader(pageIndexZeroBased);

        byte[] rawBytes = pageReader.GetImage();
        int width = pageReader.GetPageWidth();
        int height = pageReader.GetPageHeight();

        ApplyReadingFilter(rawBytes, mode);

        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), rawBytes, width * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    public BitmapSource RenderThumbnail(string filePath, int pageIndexZeroBased)
    {
        using var docReader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(180, 250));
        using var pageReader = docReader.GetPageReader(pageIndexZeroBased);

        byte[] rawBytes = pageReader.GetImage();
        int width = pageReader.GetPageWidth();
        int height = pageReader.GetPageHeight();

        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), rawBytes, width * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    public int ExportAllPagesToPng(string filePath, string outputFolder)
    {
        Directory.CreateDirectory(outputFolder);
        string stem = Path.GetFileNameWithoutExtension(filePath);
        using var docReader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(1654, 2339));
        int count = docReader.GetPageCount();

        for (int i = 0; i < count; i++)
        {
            using var pageReader = docReader.GetPageReader(i);
            byte[] raw = pageReader.GetImage();
            int w = pageReader.GetPageWidth();
            int h = pageReader.GetPageHeight();

            using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, bmp.PixelFormat);
            Marshal.Copy(raw, 0, data.Scan0, raw.Length);
            bmp.UnlockBits(data);

            bmp.Save(Path.Combine(outputFolder, $"{stem}_page_{i + 1:D3}.png"), ImageFormat.Png);
        }
        return count;
    }

    private static void ApplyReadingFilter(byte[] bgra, ReadingMode mode)
    {
        if (mode == ReadingMode.Daylight) return;

        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];

            switch (mode)
            {
                case ReadingMode.Sepia:
                    bgra[i + 2] = (byte)Math.Min(255, r * 0.96);
                    bgra[i + 1] = (byte)Math.Min(255, g * 0.91);
                    bgra[i]     = (byte)Math.Min(255, b * 0.80);
                    break;

                case ReadingMode.SmartDark:
                    int max = Math.Max(r, Math.Max(g, b));
                    int min = Math.Min(r, Math.Min(g, b));
                    if (max - min < 35)
                    {
                        double inv = 1.0 - (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                        bgra[i + 2] = (byte)(20 + inv * 206);
                        bgra[i + 1] = (byte)(26 + inv * 206);
                        bgra[i]     = (byte)(38 + inv * 202);
                    }
                    else
                    {
                        bgra[i + 2] = (byte)(r * 0.88);
                        bgra[i + 1] = (byte)(g * 0.88);
                        bgra[i]     = (byte)(b * 0.90);
                    }
                    break;

                case ReadingMode.InkSaver:
                    int gray = (int)(0.299 * r + 0.587 * g + 0.114 * b);
                    byte clean = gray > 205 ? (byte)255 : (byte)Math.Max(0, gray - 25);
                    bgra[i] = clean;
                    bgra[i + 1] = clean;
                    bgra[i + 2] = clean;
                    break;
            }
        }
    }
}
