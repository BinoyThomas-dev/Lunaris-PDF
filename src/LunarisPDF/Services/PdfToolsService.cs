using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;
using PdfSharpCore.Pdf.Security;

namespace LunarisPDF.Services;

public sealed class PdfToolsService
{
    public void MergePdfs(IEnumerable<string> inputPaths, string outputPath)
    {
        using var output = new PdfDocument();
        foreach (var path in inputPaths)
        {
            using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            for (int i = 0; i < input.PageCount; i++)
            {
                output.AddPage(input.Pages[i]);
            }
        }
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        output.Save(outputPath);
    }

    public void ExtractPages(string inputPath, string rangeExpression, string outputPath)
    {
        using var input = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        var pages = ParsePageRanges(rangeExpression, input.PageCount);
        if (pages.Count == 0)
            throw new InvalidOperationException("No valid page numbers found in range expression.");

        using var output = new PdfDocument();
        foreach (int pageNum in pages)
        {
            output.AddPage(input.Pages[pageNum - 1]);
        }
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        output.Save(outputPath);
    }

    public void RotatePage(string inputPath, int pageNumberOneBased, int deltaDegrees, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        page.Rotate = (page.Rotate + deltaDegrees + 360) % 360;
        doc.Save(outputPath);
    }

    public void DeletePage(string inputPath, int pageNumberOneBased, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        if (doc.PageCount <= 1)
            throw new InvalidOperationException("Cannot delete the only remaining page in a PDF.");

        doc.Pages.RemoveAt(pageNumberOneBased - 1);
        doc.Save(outputPath);
    }

    public void AddWatermarkAndPageNumbers(string inputPath, string? watermarkText, bool addPageNumbers, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var watermarkFont = new XFont("Arial", 42, XFontStyle.Bold);
        var footerFont = new XFont("Arial", 10, XFontStyle.Regular);

        for (int i = 0; i < doc.PageCount; i++)
        {
            var page = doc.Pages[i];
            using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

            if (!string.IsNullOrWhiteSpace(watermarkText))
            {
                var state = gfx.Save();
                gfx.TranslateTransform(page.Width / 2, page.Height / 2);
                gfx.RotateTransform(-40);
                var brush = new XSolidBrush(XColor.FromArgb(48, 120, 130, 150));
                var size = gfx.MeasureString(watermarkText, watermarkFont);
                gfx.DrawString(watermarkText, watermarkFont, brush, -size.Width / 2, size.Height / 4);
                gfx.Restore(state);
            }

            if (addPageNumbers)
            {
                string label = $"Page {i + 1} of {doc.PageCount}";
                var rect = new XRect(0, page.Height - 28, page.Width, 20);
                gfx.DrawString(label, footerFont, XBrushes.DimGray, rect, XStringFormats.Center);
            }
        }
        doc.Save(outputPath);
    }

    public void StampSignatureImage(string inputPath, int pageNumberOneBased, string signatureImagePath, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        using var xImg = XImage.FromFile(signatureImagePath);

        double maxWidth = 150;
        double scale = Math.Min(1.0, maxWidth / xImg.PixelWidth);
        double w = xImg.PixelWidth * scale;
        double h = xImg.PixelHeight * scale;

        // Place cleanly at bottom-right signature area
        double x = page.Width - w - 48;
        double y = page.Height - h - 56;
        gfx.DrawImage(xImg, x, y, w, h);
        doc.Save(outputPath);
    }

    public void ProtectPdf(string inputPath, string userPassword, string ownerPassword, bool allowPrint, bool allowCopy, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var sec = doc.SecuritySettings;
        if (!string.IsNullOrEmpty(userPassword)) sec.UserPassword = userPassword;
        sec.OwnerPassword = string.IsNullOrEmpty(ownerPassword) ? userPassword : ownerPassword;
        sec.PermitPrint = allowPrint;
        sec.PermitExtractContent = allowCopy;
        sec.PermitModifyDocument = false;
        doc.Save(outputPath);
    }

    public void ImagesToPdf(IEnumerable<string> imagePaths, string outputPath)
    {
        using var doc = new PdfDocument();
        foreach (var imgPath in imagePaths)
        {
            var page = doc.AddPage();
            using var img = XImage.FromFile(imgPath);
            page.Width = XUnit.FromPoint(img.PointWidth);
            page.Height = XUnit.FromPoint(img.PointHeight);
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawImage(img, 0, 0, page.Width, page.Height);
        }
        doc.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        doc.Save(outputPath);
    }

    public static List<int> ParsePageRanges(string expression, int maxPage)
    {
        var result = new List<int>();
        if (string.IsNullOrWhiteSpace(expression)) return result;

        foreach (var token in expression.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string part = token.Trim();
            if (part.Contains('-'))
            {
                var bounds = part.Split('-', StringSplitOptions.RemoveEmptyEntries);
                if (bounds.Length == 2 &&
                    int.TryParse(bounds[0].Trim(), out int start) &&
                    int.TryParse(bounds[1].Trim(), out int end))
                {
                    start = Math.Clamp(start, 1, maxPage);
                    end = Math.Clamp(end, 1, maxPage);
                    if (start <= end)
                    {
                        for (int p = start; p <= end; p++) result.Add(p);
                    }
                }
            }
            else if (int.TryParse(part, out int single) && single >= 1 && single <= maxPage)
            {
                result.Add(single);
            }
        }
        return result;
    }
}
