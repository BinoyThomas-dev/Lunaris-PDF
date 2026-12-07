using System.IO;
using LunarisPDF.Models;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;

namespace LunarisPDF.Services;

public sealed class PdfToolsService
{
    public PdfMetadataInfo ReadMetadata(string filePath)
    {
        var info = new FileInfo(filePath);
        using var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.InformationOnly);
        return new PdfMetadataInfo(
            info.Name,
            info.FullName,
            info.Length,
            doc.PageCount,
            $"PDF {doc.Version / 10.0:F1}",
            string.IsNullOrWhiteSpace(doc.Info.Title) ? "(Not set)" : doc.Info.Title,
            string.IsNullOrWhiteSpace(doc.Info.Author) ? "(Not set)" : doc.Info.Author,
            string.IsNullOrWhiteSpace(doc.Info.Creator) ? "(Not set)" : doc.Info.Creator,
            string.IsNullOrWhiteSpace(doc.Info.Subject) ? "(Not set)" : doc.Info.Subject);
    }

    public void MergePdfs(IEnumerable<string> inputPaths, string outputPath)
    {
        using var output = new PdfDocument();
        foreach (var path in inputPaths)
        {
            using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            for (int i = 0; i < input.PageCount; i++)
                output.AddPage(input.Pages[i]);
        }
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        output.Info.Creator = "Lunaris PDF (Blue Moon Foundation)";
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
            output.AddPage(input.Pages[pageNum - 1]);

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

    public void AddTextAnnotation(string inputPath, int pageNumberOneBased, string text, double fontSize, string colorName, string positionPreset, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

        var font = new XFont("Arial", Math.Clamp(fontSize, 8, 48), XFontStyle.Regular);
        XBrush brush = colorName switch
        {
            "Blue" => XBrushes.RoyalBlue,
            "Red" => XBrushes.Crimson,
            "Dark Gray" => XBrushes.DimGray,
            _ => XBrushes.Black
        };

        double y = positionPreset switch
        {
            "Top" => 44,
            "Bottom" => page.Height - 54,
            _ => page.Height / 2
        };

        var rect = new XRect(48, y, page.Width - 96, 80);
        gfx.DrawString(text, font, brush, rect, XStringFormats.TopLeft);
        doc.Save(outputPath);
    }

    public void AddHighlightBand(string inputPath, int pageNumberOneBased, double verticalPercentFromTop, double heightPoints, string colorName, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

        var color = colorName switch
        {
            "Green" => XColor.FromArgb(85, 74, 222, 128),
            "Blue" => XColor.FromArgb(85, 96, 165, 250),
            "Pink" => XColor.FromArgb(85, 244, 114, 182),
            _ => XColor.FromArgb(95, 250, 204, 21) // Classic Adobe Yellow
        };

        double y = Math.Clamp(verticalPercentFromTop / 100.0, 0.05, 0.90) * page.Height;
        double h = Math.Clamp(heightPoints, 12, 120);
        gfx.DrawRectangle(new XSolidBrush(color), new XRect(42, y, page.Width - 84, h));
        doc.Save(outputPath);
    }

    public void AddStickyNote(string inputPath, int pageNumberOneBased, string author, string noteText, string corner, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

        double boxW = 210;
        double boxH = 74;
        double x = corner.Contains("Right") ? page.Width - boxW - 32 : 32;
        double y = corner.Contains("Bottom") ? page.Height - boxH - 42 : 36;

        var bg = new XSolidBrush(XColor.FromArgb(235, 254, 249, 195));
        var border = new XPen(XColor.FromArgb(255, 202, 138, 4), 1.2);
        gfx.DrawRoundedRectangle(border, bg, x, y, boxW, boxH, 6, 6);

        var headerFont = new XFont("Arial", 8.5, XFontStyle.Bold);
        var bodyFont = new XFont("Arial", 8.5, XFontStyle.Regular);
        gfx.DrawString($"Note • {(string.IsNullOrWhiteSpace(author) ? "Lunaris PDF" : author)}", headerFont, XBrushes.SaddleBrown, new XRect(x + 8, y + 6, boxW - 16, 14), XStringFormats.TopLeft);
        gfx.DrawString(noteText, bodyFont, XBrushes.Black, new XRect(x + 8, y + 22, boxW - 16, boxH - 28), XStringFormats.TopLeft);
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
                        for (int p = start; p <= end; p++) result.Add(p);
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
