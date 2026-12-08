using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Docnet.Core;
using Docnet.Core.Models;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace LunarisPDF.Services;

public sealed class PdfOcrService
{
    /// <summary>
    /// Runs 100% offline Windows built-in OCR on a scanned PDF and outputs both editable text and a clean searchable PDF.
    /// </summary>
    public async Task<(string ExtractedText, int PagesProcessed)> RunOfflineOcrToEditablePdfAsync(string inputPdfPath, string outputEditablePdfPath, string outputTxtPath)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null)
            throw new InvalidOperationException("No Windows OCR language pack is enabled on this PC. Enable an English/local language pack in Windows Settings -> Time & Language.");

        var fullText = new StringBuilder();
        using var docReader = DocLib.Instance.GetDocReader(inputPdfPath, new PageDimensions(1654, 2339));
        int count = docReader.GetPageCount();

        using var outPdf = new PdfDocument();
        outPdf.Info.Creator = "Lunaris PDF Offline OCR (Blue Moon Foundation)";
        var font = new XFont("Arial", 10.5, XFontStyle.Regular);

        for (int i = 0; i < count; i++)
        {
            using var pageReader = docReader.GetPageReader(i);
            byte[] bgra = pageReader.GetImage();
            int w = pageReader.GetPageWidth();
            int h = pageReader.GetPageHeight();

            using var softwareBitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);
            softwareBitmap.CopyFromBuffer(bgra.AsBuffer());

            var result = await engine.RecognizeAsync(softwareBitmap);
            string pageText = string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));

            fullText.AppendLine($"=== Page {i + 1} ===");
            fullText.AppendLine(pageText);
            fullText.AppendLine();

            var pdfPage = outPdf.AddPage();
            using var gfx = XGraphics.FromPdfPage(pdfPage);
            double y = 42;
            foreach (var line in result.Lines)
            {
                if (y > pdfPage.Height - 40) break;
                gfx.DrawString(line.Text, font, XBrushes.Black, new XRect(42, y, pdfPage.Width - 84, 18), XStringFormats.TopLeft);
                y += 16;
            }
        }

        string textOutput = fullText.ToString();
        File.WriteAllText(outputTxtPath, textOutput, Encoding.UTF8);
        outPdf.Save(outputEditablePdfPath);
        return (textOutput, count);
    }
}
