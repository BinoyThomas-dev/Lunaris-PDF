using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Docnet.Core;
using Docnet.Core.Models;
using LunarisPDF.Models;
using PdfSharpCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;

namespace LunarisPDF.Services;

public sealed class PageRestructureItem
{
    public string SourceFilePath { get; set; } = string.Empty;
    public int SourcePageIndexZeroBased { get; set; }
    public int RotationDelta { get; set; }
    public bool IsBlankPage { get; set; }
    public string DisplayLabel { get; set; } = string.Empty;
}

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

    public void CreatePdfFromText(string title, string bodyText, string outputPath,
        string author = "", string pageSizeName = "A4", string fontFamily = "Arial")
    {
        using var doc = new PdfDocument();
        doc.Info.Title = title;
        if (!string.IsNullOrWhiteSpace(author)) doc.Info.Author = author;
        doc.Info.Creator = "Lunaris PDF (Blue Moon Foundation)";

        PageSize size = pageSizeName.Equals("Letter", StringComparison.OrdinalIgnoreCase) ? PageSize.Letter : PageSize.A4;
        var page = doc.AddPage();
        page.Size = size;
        var gfx = XGraphics.FromPdfPage(page);

        string safeFont = string.IsNullOrWhiteSpace(fontFamily) ? "Arial" : fontFamily;
        var titleFont = new XFont(safeFont, 20, XFontStyle.Bold);
        var h1Font = new XFont(safeFont, 15, XFontStyle.Bold);
        var h2Font = new XFont(safeFont, 12.5, XFontStyle.Bold);
        var subFont = new XFont(safeFont, 10, XFontStyle.Italic);
        var bodyFont = new XFont(safeFont, 11, XFontStyle.Regular);

        double margin = 52;
        double maxW = page.Width - margin * 2;
        double y = margin;

        void NewPage()
        {
            gfx.Dispose();
            page = doc.AddPage();
            page.Size = size;
            gfx = XGraphics.FromPdfPage(page);
            y = margin;
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            foreach (var line in WrapLines(gfx, title, titleFont, maxW))
            {
                gfx.DrawString(line, titleFont, XBrushes.MidnightBlue, new XRect(margin, y, maxW, 28), XStringFormats.TopLeft);
                y += 26;
            }
            if (!string.IsNullOrWhiteSpace(author))
            {
                gfx.DrawString($"{author}  \u2022  {DateTime.Now:MMMM d, yyyy}", subFont, XBrushes.DimGray, new XRect(margin, y, maxW, 18), XStringFormats.TopLeft);
                y += 20;
            }
            gfx.DrawLine(new XPen(XColor.FromArgb(255, 203, 213, 225), 1), margin, y + 2, page.Width - margin, y + 2);
            y += 18;
        }

        foreach (var rawLine in bodyText.Replace("\r\n", "\n").Split('\n'))
        {
            string trimmed = rawLine.Trim();
            if (trimmed == "---") { NewPage(); continue; }
            if (string.IsNullOrEmpty(trimmed)) { y += 10; continue; }

            XFont activeFont = bodyFont;
            XBrush activeBrush = XBrushes.Black;
            double indent = 0;
            string renderText = rawLine;

            if (trimmed.StartsWith("## "))
            {
                activeFont = h2Font; activeBrush = XBrushes.MidnightBlue; renderText = trimmed[3..]; y += 4;
            }
            else if (trimmed.StartsWith("# "))
            {
                activeFont = h1Font; activeBrush = XBrushes.MidnightBlue; renderText = trimmed[2..]; y += 8;
            }
            else if (trimmed.StartsWith("- ") || trimmed.StartsWith("* "))
            {
                indent = 16; renderText = "\u2022  " + trimmed[2..];
            }

            double lineH = activeFont.Size * 1.5;
            foreach (var wrapped in WrapLines(gfx, renderText, activeFont, maxW - indent))
            {
                if (y + lineH > page.Height - margin) NewPage();
                gfx.DrawString(wrapped, activeFont, activeBrush, new XRect(margin + indent, y, maxW - indent, lineH), XStringFormats.TopLeft);
                y += lineH;
            }
        }

        gfx.Dispose();
        doc.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        doc.Save(outputPath);
    }

    /// <summary>
    /// Restructures a PDF in a single atomic pass: reorder pages, rotate individual pages,
    /// duplicate, delete, insert blank pages, splice in pages from external PDFs, and update metadata.
    /// </summary>
    public void RestructurePdf(
        IEnumerable<PageRestructureItem> plan,
        string outputPath,
        string? newTitle = null,
        string? newAuthor = null,
        string? newSubject = null)
    {
        var items = plan.ToList();
        if (items.Count == 0) throw new InvalidOperationException("A PDF must contain at least one page.");

        var openSources = new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var output = new PdfDocument();
            output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;

            foreach (var item in items)
            {
                if (item.IsBlankPage)
                {
                    var blank = output.AddPage();
                    blank.Size = PageSize.A4;
                    continue;
                }

                string fullSrc = Path.GetFullPath(item.SourceFilePath);
                if (!openSources.TryGetValue(fullSrc, out var srcDoc))
                {
                    srcDoc = PdfReader.Open(fullSrc, PdfDocumentOpenMode.Import);
                    openSources[fullSrc] = srcDoc;
                }

                if (item.SourcePageIndexZeroBased < 0 || item.SourcePageIndexZeroBased >= srcDoc.PageCount)
                    continue;

                var added = output.AddPage(srcDoc.Pages[item.SourcePageIndexZeroBased]);
                if (item.RotationDelta != 0)
                    added.Rotate = (added.Rotate + item.RotationDelta + 360) % 360;
            }

            if (output.PageCount == 0)
                throw new InvalidOperationException("No valid pages remained to save.");

            if (!string.IsNullOrWhiteSpace(newTitle)) output.Info.Title = newTitle.Trim();
            if (!string.IsNullOrWhiteSpace(newAuthor)) output.Info.Author = newAuthor.Trim();
            if (!string.IsNullOrWhiteSpace(newSubject)) output.Info.Subject = newSubject.Trim();
            output.Info.Creator = "Lunaris PDF (Blue Moon Foundation)";
            output.Save(outputPath);
        }
        finally
        {
            foreach (var d in openSources.Values) d.Dispose();
        }
    }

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

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline';\">");
        sb.AppendLine($"<title>{WebUtility.HtmlEncode(formTitle)}</title>");
        sb.AppendLine("<style>body{font-family:Segoe UI,sans-serif;background:#0f141f;color:#f1f5f9;display:flex;justify-content:center;padding:40px 16px}.card{background:#171e2e;border:1px solid #29354d;border-radius:14px;padding:28px;max-width:560px;width:100%}h1{margin:0 0 6px;font-size:22px}p.sub{color:#94a3b8;font-size:13px;margin:0 0 22px}label{display:block;font-size:13px;margin:12px 0 5px;color:#cbd5e1}input{width:100%;box-sizing:border-box;padding:10px 12px;border-radius:8px;border:1px solid #334155;background:#0f141f;color:#f8fafc;font-size:14px}button{margin-top:20px;background:#2563eb;color:#fff;border:0;padding:11px 18px;border-radius:8px;font-weight:600;cursor:pointer;margin-right:8px}</style></head><body><div class='card'>");
        sb.AppendLine($"<h1>{WebUtility.HtmlEncode(formTitle)}</h1><p class='sub'>Generated offline by Lunaris PDF (Blue Moon Foundation)</p><form onsubmit='event.preventDefault();window.print();'>");
        foreach (var lbl in labels)
            sb.AppendLine($"<label>{WebUtility.HtmlEncode(lbl)}</label><input type='text' name='{WebUtility.HtmlEncode(lbl)}' required />");
        sb.AppendLine("<button type='submit'>Print / Save as PDF</button></form></div></body></html>");
        File.WriteAllText(htmlOutputPath, sb.ToString(), Encoding.UTF8);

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
        gfx.DrawString($"Note \u2022 {(string.IsNullOrWhiteSpace(author) ? "Lunaris PDF" : author)}", new XFont("Arial", 8.5, XFontStyle.Bold), XBrushes.SaddleBrown, new XRect(x + 8, y + 6, boxW - 16, 14), XStringFormats.TopLeft);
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
            gfx.DrawString($"{signerLabel} \u2022 {DateTime.Now:yyyy-MM-dd}", new XFont("Arial", 8.5, XFontStyle.Regular), XBrushes.DimGray, new XRect(x, y + h + 3, w + 20, 16), XStringFormats.TopLeft);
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

    public void ImagesToPdf(IEnumerable<string> imagePaths, string outputPath, bool fitToA4 = false)
    {
        using var doc = new PdfDocument();
        foreach (var imgPath in imagePaths)
        {
            var page = doc.AddPage();
            using var img = XImage.FromFile(imgPath);
            if (fitToA4)
            {
                page.Size = PageSize.A4;
                double margin = 24;
                double maxW = page.Width - margin * 2;
                double maxH = page.Height - margin * 2;
                double ratio = Math.Min(maxW / img.PointWidth, maxH / img.PointHeight);
                double drawW = img.PointWidth * ratio;
                double drawH = img.PointHeight * ratio;
                double x = (page.Width - drawW) / 2;
                double y = (page.Height - drawH) / 2;
                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(img, x, y, drawW, drawH);
            }
            else
            {
                page.Width = XUnit.FromPoint(img.PointWidth);
                page.Height = XUnit.FromPoint(img.PointHeight);
                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(img, 0, 0, page.Width, page.Height);
            }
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

    private static List<string> WrapLines(XGraphics gfx, string text, XFont font, double maxWidth)
    {
        var lines = new List<string>();
        var words = text.Split(' ');
        var sb = new StringBuilder();
        foreach (var word in words)
        {
            string candidate = sb.Length == 0 ? word : $"{sb} {word}";
            if (gfx.MeasureString(candidate, font).Width > maxWidth && sb.Length > 0)
            {
                lines.Add(sb.ToString());
                sb.Clear();
                sb.Append(word);
            }
            else
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(word);
            }
        }
        if (sb.Length > 0) lines.Add(sb.ToString());
        return lines;
    }

    public (string Text, double AvgFontSize) ExtractSelectedRegionText(
        string pdfPath, int pageNumberOneBased,
        double normLeft, double normTop, double normRight, double normBottom)
    {
        try
        {
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(pdfPath);
            if (pageNumberOneBased < 1 || pageNumberOneBased > pdf.NumberOfPages)
                return ("", 11.0);
            var page = pdf.GetPage(pageNumberOneBased);
            double pw = page.Width;
            double ph = page.Height;

            // Convert top-down normalized coordinates to PdfPig bottom-up coordinates
            double selLeft = Math.Min(normLeft, normRight) * pw;
            double selRight = Math.Max(normLeft, normRight) * pw;
            double selTopPdf = ph * (1.0 - Math.Min(normTop, normBottom));
            double selBottomPdf = ph * (1.0 - Math.Max(normTop, normBottom));

            var matched = page.GetWords()
                .Where(w =>
                {
                    double cx = (w.BoundingBox.Left + w.BoundingBox.Right) / 2.0;
                    double cy = (w.BoundingBox.Bottom + w.BoundingBox.Top) / 2.0;
                    return cx >= selLeft - 4 && cx <= selRight + 4 && cy >= selBottomPdf - 4 && cy <= selTopPdf + 4;
                })
                .OrderByDescending(w => Math.Round(w.BoundingBox.Bottom / 5.0) * 5.0)
                .ThenBy(w => w.BoundingBox.Left)
                .ToList();

            if (matched.Count == 0) return ("", 11.0);
            double avgPt = matched.SelectMany(w => w.Letters).Select(l => l.PointSize).DefaultIfEmpty(11.0).Average();
            return (string.Join(" ", matched.Select(w => w.Text)), avgPt);
        }
        catch { return ("", 11.0); }
    }

    public void ReplaceTextInNormalizedRegion(
        string inputPath, int pageNumberOneBased,
        double normLeft, double normTop, double normRight, double normBottom,
        string newText, double fontSize, string textColorName, string bgFillName, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

        double x = Math.Clamp(Math.Min(normLeft, normRight), 0, 0.98) * page.Width;
        double y = Math.Clamp(Math.Min(normTop, normBottom), 0, 0.98) * page.Height;
        double w = Math.Max(24, Math.Abs(normRight - normLeft) * page.Width);
        double h = Math.Max(16, Math.Abs(normBottom - normTop) * page.Height);

        if (!bgFillName.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
        {
            XBrush bgBrush = bgFillName.Equals("Cream", StringComparison.OrdinalIgnoreCase)
                ? new XSolidBrush(XColor.FromArgb(255, 254, 250, 236))
                : XBrushes.White;
            gfx.DrawRectangle(bgBrush, new XRect(x - 2, y - 2, w + 4, h + 4));
        }

        if (!string.IsNullOrEmpty(newText))
        {
            var font = new XFont("Arial", Math.Clamp(fontSize, 7, 48), XFontStyle.Regular);
            XBrush brush = textColorName switch
            {
                "Blue" => XBrushes.RoyalBlue,
                "Red" => XBrushes.Crimson,
                "Dark Gray" => XBrushes.DimGray,
                _ => XBrushes.Black
            };
            double lineH = font.Size * 1.35;
            double curY = y;
            foreach (var rawLine in newText.Replace("\r\n", "\n").Split('\n'))
            {
                foreach (var wrapped in WrapLines(gfx, rawLine, font, Math.Max(40, w)))
                {
                    gfx.DrawString(wrapped, font, brush, new XRect(x, curY, Math.Max(40, w), lineH + 4), XStringFormats.TopLeft);
                    curY += lineH;
                }
            }
        }

        doc.Save(outputPath);
    }

    public void HighlightNormalizedRegion(
        string inputPath, int pageNumberOneBased,
        double normLeft, double normTop, double normRight, double normBottom, string outputPath)
    {
        using var doc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        var page = doc.Pages[pageNumberOneBased - 1];
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

        double x = Math.Clamp(Math.Min(normLeft, normRight), 0, 0.98) * page.Width;
        double y = Math.Clamp(Math.Min(normTop, normBottom), 0, 0.98) * page.Height;
        double w = Math.Max(12, Math.Abs(normRight - normLeft) * page.Width);
        double h = Math.Max(12, Math.Abs(normBottom - normTop) * page.Height);

        gfx.DrawRectangle(new XSolidBrush(XColor.FromArgb(95, 250, 204, 21)), new XRect(x, y, w, h));
        doc.Save(outputPath);
    }

}
