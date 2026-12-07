using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using Docnet.Core;
using Docnet.Core.Models;
using LunarisPDF.Models;

namespace LunarisPDF.Services;

public sealed class PdfPrintService
{
    public void PrintDocumentInteractive(string filePath, bool inkSaverGrayscale = false)
    {
        using var printDialog = new System.Windows.Forms.PrintDialog
        {
            AllowSomePages = true,
            UseEXDialog = true
        };

        using var printDoc = BuildPrintDocument(filePath, inkSaverGrayscale);
        printDialog.Document = printDoc;

        if (printDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            printDoc.Print();
        }
    }

    public void PrintToPdf(string filePath, string outputPdfPath, bool inkSaverGrayscale = false)
    {
        using var printDoc = BuildPrintDocument(filePath, inkSaverGrayscale);
        printDoc.PrinterSettings.PrinterName = "Microsoft Print to PDF";

        if (!printDoc.PrinterSettings.IsValid)
        {
            throw new InvalidOperationException(
                "Windows 'Microsoft Print to PDF' printer is not enabled on this PC. " +
                "Use Tools -> Optimize PDF or Extract Pages to export directly.");
        }

        printDoc.PrinterSettings.PrintToFile = true;
        printDoc.PrinterSettings.PrintFileName = outputPdfPath;
        printDoc.PrintController = new StandardPrintController();
        printDoc.Print();
    }

    private static PrintDocument BuildPrintDocument(string filePath, bool inkSaverGrayscale)
    {
        var doc = new PrintDocument { DocumentName = System.IO.Path.GetFileName(filePath) };
        int currentPage = 0;
        int totalPages = 0;

        doc.BeginPrint += (_, _) =>
        {
            using var reader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(1654, 2339));
            totalPages = reader.GetPageCount();
            currentPage = 0;
        };

        doc.PrintPage += (_, e) =>
        {
            using var reader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(1654, 2339));
            using var pageReader = reader.GetPageReader(currentPage);
            byte[] raw = pageReader.GetImage();
            int w = pageReader.GetPageWidth();
            int h = pageReader.GetPageHeight();

            if (inkSaverGrayscale)
            {
                for (int i = 0; i < raw.Length; i += 4)
                {
                    int gray = (int)(0.299 * raw[i + 2] + 0.587 * raw[i + 1] + 0.114 * raw[i]);
                    byte clean = gray > 205 ? (byte)255 : (byte)Math.Max(0, gray - 20);
                    raw[i] = clean;
                    raw[i + 1] = clean;
                    raw[i + 2] = clean;
                }
            }

            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, bmp.PixelFormat);
            Marshal.Copy(raw, 0, data.Scan0, raw.Length);
            bmp.UnlockBits(data);

            e.Graphics?.DrawImage(bmp, e.PageBounds);
            currentPage++;
            e.HasMorePages = currentPage < totalPages;
        };

        return doc;
    }
}
