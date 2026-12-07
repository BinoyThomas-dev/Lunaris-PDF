using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Docnet.Core;
using Docnet.Core.Models;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;

namespace LunarisPDF.Services;

public enum OptimizationPreset
{
    LosslessStructural,
    Print300Dpi,
    Balanced150Dpi,
    Screen96Dpi
}

public sealed record OptimizationResult(long OriginalBytes, long OptimizedBytes, string OutputPath)
{
    public double SavingsPercent => OriginalBytes == 0
        ? 0
        : Math.Max(0, (1.0 - (double)OptimizedBytes / OriginalBytes) * 100.0);
}

public sealed class PdfOptimizerService
{
    public OptimizationResult Optimize(string inputPath, string outputPath, OptimizationPreset preset)
    {
        long originalSize = new FileInfo(inputPath).Length;

        if (preset == OptimizationPreset.LosslessStructural)
        {
            OptimizeLossless(inputPath, outputPath);
        }
        else
        {
            var (maxWidth, maxHeight, jpegQuality) = preset switch
            {
                OptimizationPreset.Print300Dpi => (2480, 3508, 88),
                OptimizationPreset.Balanced150Dpi => (1240, 1754, 72),
                _ => (850, 1200, 56)
            };

            OptimizeRasterizedJpeg(inputPath, outputPath, maxWidth, maxHeight, jpegQuality);
        }

        long finalSize = new FileInfo(outputPath).Length;
        return new OptimizationResult(originalSize, finalSize, outputPath);
    }

    private static void OptimizeLossless(string inputPath, string outputPath)
    {
        using var input = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        output.Options.UseFlateDecoderForJpegImages = PdfUseFlateDecoderForJpegImages.Automatic;
        output.Options.CompressContentStreams = true;
        output.Options.NoCompression = false;

        for (int i = 0; i < input.PageCount; i++)
            output.AddPage(input.Pages[i]);

        // Strip metadata bloat for privacy & compactness
        output.Info.Creator = "Lunaris PDF";
        output.Info.Author = string.Empty;
        output.Info.Subject = string.Empty;
        output.Save(outputPath);
    }

    private static void OptimizeRasterizedJpeg(string inputPath, string outputPath, int maxWidth, int maxHeight, int quality)
    {
        var jpegCodec = ImageCodecInfo.GetImageEncoders()
            .First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var encoderParams = new EncoderParameters(1);
        encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);

        using var docReader = DocLib.Instance.GetDocReader(inputPath, new PageDimensions(maxWidth, maxHeight));
        using var output = new PdfDocument();
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;

        int pageCount = docReader.GetPageCount();
        for (int i = 0; i < pageCount; i++)
        {
            using var pageReader = docReader.GetPageReader(i);
            byte[] bgra = pageReader.GetImage();
            int w = pageReader.GetPageWidth();
            int h = pageReader.GetPageHeight();

            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, bmp.PixelFormat);
            Marshal.Copy(bgra, 0, data.Scan0, bgra.Length);
            bmp.UnlockBits(data);

            using var ms = new MemoryStream();
            bmp.Save(ms, jpegCodec, encoderParams);
            byte[] jpegBytes = ms.ToArray();

            var page = output.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(595.0 * h / Math.Max(1, w));

            using var gfx = XGraphics.FromPdfPage(page);
            using var xImg = XImage.FromStream(() => new MemoryStream(jpegBytes));
            gfx.DrawImage(xImg, 0, 0, page.Width, page.Height);
        }

        output.Info.Creator = "Lunaris PDF";
        output.Save(outputPath);
    }
}
