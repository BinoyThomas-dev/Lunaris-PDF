using System.Windows;
using System.Windows.Controls;
using LunarisPDF.Helpers;
using LunarisPDF.Models;

namespace LunarisPDF.Dialogs;

public partial class DocumentPropertiesDialog : Window
{
    public DocumentPropertiesDialog(PdfMetadataInfo meta)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
        AddRow("File Name", meta.FileName);
        AddRow("Location", meta.FullPath);
        AddRow("File Size", $"{meta.FileSizeBytes / 1024.0:F1} KB ({meta.FileSizeBytes:N0} bytes)");
        AddRow("Pages & Format", $"{meta.PageCount} page(s) \u2022 {meta.PdfVersion}");
        AddRow("Title", meta.Title);
        AddRow("Author", meta.Author);
        AddRow("Creator", meta.Creator);
        AddRow("Security Mode", "Static Bitmap Sandbox (PDF JavaScript & XFA Disabled)");
    }
    private void AddRow(string label, string value)
    {
        PropsPanel.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = (System.Windows.Media.Brush)FindResource("TextMutedBrush") });
        PropsPanel.Children.Add(new TextBlock { Text = value, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 8) });
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
