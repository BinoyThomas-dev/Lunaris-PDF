using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Docnet.Core;
using Docnet.Core.Models;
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
            info.Name, info.FullName, info.Length, doc.PageCount,
            $"PDF {doc.Version / 10.0:F1}",
            string.IsNullOrWhiteSpace(doc.Info.Title) ? "(Not set)" : doc.Info.Title,
            string.IsNullOrWhiteSpace(doc.Info.Author) ? "(Not set)" : doc.Info.Author,
            string.IsNullOrWhiteSpace(doc.Info.Creator) ? "(Not set)" : doc.Info.Creator,
            string.IsNullOrWhiteSpace(doc.Info.Subject) ? "(Not set)" : doc.Info.Subject);
    }

    public void CreatePdfFromText(string title, string bodyText, string outputPath)
    {
        using var doc = new PdfDocument();
        doc.Info.Title = title;
        doc.Info.Creator = "Lunaris PDF (Blue Moon Foundation)";
        var page = doc.AddPage();
        var gfx = XGraphics.FromPdfPage(page);

        var titleFont = new XFont("Arial", 18, XFontStyle.Bold);
        var bodyFont = new XFont("Arial", 11, XFontStyle.Regular);
        double y = 48;

        if (!string.IsNullOrWhiteSpace(title))
        {
            gfx.DrawString(title, titleFont, XBrushes.Black, new XRect(48, y, page.Width - 96, 28), XStringFormats.TopLeft);
            y += 38;
        }

        foreach (var rawLine in bodyText.Replace("\r\n", "\n").Split('\n'))
        {
            if (y > page.Height - 52)
            {
                gfx.Dispose();
                page = doc.AddPage();
                gfx = XGraphics.FromPdfPage(page);
                y = 48;
            }
            gfx.DrawString(rawLine, bodyFont, XBrushes.Black, new XRect(48, y, page.Width - 96, 18), XStringFormats.TopLeft);
            y += 18;
        }
        gfx.Dispose();
        doc.Save(outputPath);
    }

    /// <summary>
    /// True permanent redaction: burns solid black redaction bands into a rasterized copy of the target page,
    /// permanently destroying underlying selectable text and vector objects.
    /// </summary>
    public void RedactPagePermanently(string inputPath, int pageNumberOneBased, double topPercent, double heightPercent, string outputPath)
    {
        using var input = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;

        for (int i = 0; i < input.PageCount; i++)
        {
            if (i != pageNumberOneBased - 1)
            {
                output.AddPage(input.Pages[i]);
                continue;
            }

            using var docReader = DocLib.Instance.GetDocReader(inputPath, new PageDimensions(1654, 2339));
            using var pageReader = docReader.GetPageReader(i);
            byte[] raw = pageReader.GetImage();
            int w = pageReader.GetPageWidth();
            int h = pageReader.GetPageHeight();

            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, bmp.PixelFormat);
            Marshal.Copy(raw, 0, data.Scan0, raw.Length);
            bmp.UnlockBits(data);

            using (var g = Graphics.FromImage(bmp))
            {
                int ry = (int)(Math.Clamp(topPercent, 0, 95) / 100.0 * h);
                int rh = (int)(Math.Clamp(heightPercent, 3, 50) / 100.0 * h);
                g.FillRectangle(Brushes.Black, new Rectangle(0, ry, w, rh));
            }

            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            byte[] pngBytes = ms.ToArray();

            var newPage = output.AddPage();
            newPage.Width = XUnit.FromPoint(595);
            newPage.Height = XUnit.FromPoint(595.0 * h / Math.Max(1, w));
            using var gfx = XGraphics.FromPdfPage(newPage);
            using var xImg = XImage.FromStream(() => new MemoryStream(pngBytes));
            gfx.DrawImage(xImg, 0, 0, newPage.Width, newPage.Height);
        }

        output.Info.Creator = "Lunaris PDF (Permanently Redacted)";
        output.Save(outputPath);
    }

    public void CreateWebFormAndPdf(string formTitle, IEnumerable<string> fieldLabels, string htmlOutputPath, string pdfOutputPath)
    {
        var labels = fieldLabels.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()).ToList();

        // 1. Standalone HTML Web Form
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline';\">");
        sb.AppendLine($"<title>{WebUtility.HtmlEncode(formTitle)}</title>");
        sb.AppendLine("<style>body{font-family:Segoe UI,sans-serif;background:#0f141f;color:#f1f5f9;display:flex;justify-content:center;padding:40px 16px}.card{background:#171e2e;border:1px solid #29354d;border-radius:14px;padding:28px;max-width:560px;width:100%}h1{margin:0 0 6px;font-size:22px}p.sub{color:#94a3b8;font-size:13px;margin:0 0 22px}label{display:block;font-size:13px;margin:12px 0 5px;color:#cbd5e1}input{width:100%;box-sizing:border-box;padding:10px 12px;border-radius:8px;border:1px solid #334155;background:#0f141f;color:#f8fafc;font-size:14px}button{margin-top:20px;background:#2563eb;color:#fff;border:0;padding:11px 18px;border-radius:8px;font-weight:600;cursor:pointer;margin-right:8px}</style></head><body><div class='card'>");
        sb.AppendLine($"<h1>{WebUtility.HtmlEncode(formTitle)}</h1><p class='sub'>Generated offline by Lunaris PDF (Blue Moon Foundation)</p><form onsubmit='event.preventDefault();window.print();'>");
        foreach (var lbl in labels)
            sb.AppendLine($"<label>{WebUtility.HtmlEncode(lbl)}</label><input type='text' name='{WebUtility.HtmlEncode(lbl)}' required />");
        sb.AppendLine("<button type='submit'>Print / Save as PDF</button></form></div></body></html>");
        File.WriteAllText(htmlOutputPath, sb.ToString(), Encoding.UTF8);

        // 2. Matching Printable PDF Form
        using var doc = new PdfDocument();
        doc.Info.Title = formTitle;
        doc.Info.Creator = "Lunaris PDF Form Builder";
        var page = doc.AddPage();
        using var gfx = XGraphics.FromPdfPage(page);
        var titleFont = new XFont("Arial", 18, XFontStyle.Bold);
        var labelFont = new XFont("Arial", 11, XFontStyle.Bold);
        double y = 52;
        gfx.DrawString(formTitle, titleFont, XBrushes.Black, new XRect(48, y, page.Width - 96, 28), XStringFormats.TopLeft);
        y += 42;

        foreach (var lbl in labels)
        {
            if (y > page.Height - 70) break;
            gfx.DrawString(lbl, labelFont, XBrushes.Black, new XRect(48, y, page.Width - 96, 18), XStringFormats.TopLeft);
            y += 18;
            gfx.DrawRectangle(XPens.Gray, new XRect(48, y, page.Width - 96, 24));
            y += 38;
        }
        doc.Save(pdfOutputPath);
    }

    public void MergePdfs(IEnumerable<string> inputPaths, string outputPath)
    {
        using var output = new PdfDocument();
        foreach (var path in inputPaths)
        {
            using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            for (int i = 0; i < input.PageCount; i++) output.AddPage(input.Pages[i]);
        }
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        output.Save(outputPath);
    }

    public void ExtractPages(string inputPath, string rangeExpression, string outputPath)
    {
        using var input = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        var pages = ParsePageRanges(rangeExpression, input.PageCount);
        if (pages.Count == 0) throw new InvalidOperationException("No valid page numbers found in range expression.");
        using var output = new PdfDocument();
        foreach (int pageNum in pages) output.AddPage(input.Pages[pageNum - 1]);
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
        if (doc.PageCount <= 1) throw new InvalidOperationException("Cannot delete the only remaining page.");
        doc.Pages.RemoveAt(pageNumberOneBased - 1);
        doc.Save(outputPath);
    }

    public void AddTextAnnotation(string inputPath, int pageNumberOneBased, string text, double fontSize, string colorName, string positionPreset, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        var font = new XFont("Arial", Math.Clamp(fontSize, 8, 48), XFontStyle.Regular);
        XBrush brush = colorName switch { "Blue" => XBrushes.RoyalBlue, "Red" => XBrushes.Crimson, "Dark Gray" => XBrushes.DimGray, _ => XBrushes.Black };
        double y = positionPreset switch { "Top" => 44, "Bottom" => page.Height - 54, _ => page.Height / 2 };
        gfx.DrawString(text, font, brush, new XRect(48, y, page.Width - 96, 80), XStringFormats.TopLeft);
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
            _ => XColor.FromArgb(95, 250, 204, 21)
        };
        double y = Math.Clamp(verticalPercentFromTop / 100.0, 0.05, 0.90) * page.Height;
        gfx.DrawRectangle(new XSolidBrush(color), new XRect(42, y, page.Width - 84, Math.Clamp(heightPoints, 12, 120)));
        doc.Save(outputPath);
    }

    public void AddStickyNote(string inputPath, int pageNumberOneBased, string author, string noteText, string corner, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        double boxW = 210, boxH = 74;
        double x = corner.Contains("Right") ? page.Width - boxW - 32 : 32;
        double y = corner.Contains("Bottom") ? page.Height - boxH - 42 : 36;
        gfx.DrawRoundedRectangle(new XPen(XColor.FromArgb(255, 202, 138, 4), 1.2), new XSolidBrush(XColor.FromArgb(235, 254, 249, 195)), x, y, boxW, boxH, 6, 6);
        gfx.DrawString($"Note • {(string.IsNullOrWhiteSpace(author) ? "Lunaris PDF" : author)}", new XFont("Arial", 8.5, XFontStyle.Bold), XBrushes.SaddleBrown, new XRect(x + 8, y + 6, boxW - 16, 14), XStringFormats.TopLeft);
        gfx.DrawString(noteText, new XFont("Arial", 8.5, XFontStyle.Regular), XBrushes.Black, new XRect(x + 8, y + 22, boxW - 16, boxH - 28), XStringFormats.TopLeft);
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
                var size = gfx.MeasureString(watermarkText, watermarkFont);
                gfx.DrawString(watermarkText, watermarkFont, new XSolidBrush(XColor.FromArgb(48, 120, 130, 150)), -size.Width / 2, size.Height / 4);
                gfx.Restore(state);
            }
            if (addPageNumbers)
                gfx.DrawString($"Page {i + 1} of {doc.PageCount}", footerFont, XBrushes.DimGray, new XRect(0, page.Height - 28, page.Width, 20), XStringFormats.Center);
        }
        doc.Save(outputPath);
    }

    public void StampSignatureImage(string inputPath, int pageNumberOneBased, string signatureImagePath, string? signerLabel, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        using var xImg = XImage.FromFile(signatureImagePath);
        double maxWidth = 155;
        double scale = Math.Min(1.0, maxWidth / xImg.PixelWidth);
        double w = xImg.PixelWidth * scale, h = xImg.PixelHeight * scale;
        double x = page.Width - w - 48, y = page.Height - h - 64;
        gfx.DrawImage(xImg, x, y, w, h);
        if (!string.IsNullOrWhiteSpace(signerLabel))
            gfx.DrawString($"{signerLabel} • {DateTime.Now:yyyy-MM-dd}", new XFont("Arial", 8.5, XFontStyle.Regular), XBrushes.DimGray, new XRect(x, y + h + 3, w + 20, 16), XStringFormats.TopLeft);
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
                if (bounds.Length == 2 && int.TryParse(bounds[0].Trim(), out int s) && int.TryParse(bounds[1].Trim(), out int e))
                {
                    s = Math.Clamp(s, 1, maxPage); e = Math.Clamp(e, 1, maxPage);
                    if (s <= e) for (int p = s; p <= e; p++) result.Add(p);
                }
            }
            else if (int.TryParse(part, out int single) && single >= 1 && single <= maxPage) result.Add(single);
        }
        return result;
    }
}
