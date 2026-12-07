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
                    // Soft lunar inversion: remap white paper to #141A26 and black ink to #E2E8F0
                    // while preserving saturated accent colors where possible.
                    int max = Math.Max(r, Math.Max(g, b));
                    int min = Math.Min(r, Math.Min(g, b));
                    int sat = max - min;

                    if (sat < 35)
                    {
                        double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                        double inv = 1.0 - lum;
                        bgra[i + 2] = (byte)(20 + inv * 206);
                        bgra[i + 1] = (byte)(26 + inv * 206);
                        bgra[i]     = (byte)(38 + inv * 202);
                    }
                    else
                    {
                        // Slightly dim bright colored visuals so they do not glare in dark mode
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
