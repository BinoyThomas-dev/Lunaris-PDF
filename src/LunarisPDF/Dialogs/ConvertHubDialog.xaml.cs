using System.IO;
using System.Windows;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public enum ConvertActionKind
{
    None,
    WordToPdf,
    ExcelToPdf,
    PowerPointToPdf,
    ImagesToPdf,
    PdfToWordEditable,
    PdfToWordExact,
    PdfToExcel,
    PdfToPowerPoint,
    PdfToPng,
    PdfToJpg
}

public partial class ConvertHubDialog : Window
{
    public ConvertActionKind SelectedAction { get; private set; } = ConvertActionKind.None;
    public bool FitImagesToA4 => FitImagesToA4Check.IsChecked == true;

    public ConvertHubDialog(string? activePdfPath)
    {
        InitializeComponent();
        ActiveDocHint.Text = string.IsNullOrWhiteSpace(activePdfPath)
            ? "No active PDF open (export options will ask you to pick a PDF)."
            : $"Active PDF: {Path.GetFileName(activePdfPath)}";
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void Choose(ConvertActionKind action) { SelectedAction = action; DialogResult = true; }

    private void WordToPdf_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.WordToPdf);
    private void ExcelToPdf_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.ExcelToPdf);
    private void PowerPointToPdf_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.PowerPointToPdf);
    private void ImagesToPdf_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.ImagesToPdf);
    private void PdfToWordEditable_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.PdfToWordEditable);
    private void PdfToWordExact_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.PdfToWordExact);
    private void PdfToExcel_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.PdfToExcel);
    private void PdfToPowerPoint_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.PdfToPowerPoint);
    private void PdfToPng_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.PdfToPng);
    private void PdfToJpg_Click(object sender, RoutedEventArgs e) => Choose(ConvertActionKind.PdfToJpg);
    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
