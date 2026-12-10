using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public enum SelectedTextAction { Cancel, ReplaceText, HighlightOnly, CopyOnly }

public partial class EditSelectedTextDialog : Window
{
    public SelectedTextAction Action { get; private set; } = SelectedTextAction.Cancel;
    public string EditedText => EditTextBox.Text;
    public double FontSizePt => double.TryParse(FontSizeBox.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double v) ? Math.Clamp(v, 7, 48) : 11;
    public string TextColorName => (ColorBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Black";
    public string BackgroundFillName => (BgBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "White";

    public EditSelectedTextDialog(string extractedText, double detectedFontSize, int pageNumber)
    {
        InitializeComponent();
        EditTextBox.Text = extractedText;
        FontSizeBox.Text = Math.Clamp(Math.Round(detectedFontSize, 1), 8, 36).ToString("0.#", CultureInfo.InvariantCulture);
        RegionHintText.Text = string.IsNullOrWhiteSpace(extractedText)
            ? $"Page {pageNumber} \u2022 No selectable text found in box (type new text to stamp over this region)."
            : $"Page {pageNumber} \u2022 Detected text in selected area. Changes keep a Ctrl+Z undo backup.";
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
        Loaded += (_, _) => { EditTextBox.Focus(); EditTextBox.SelectAll(); };
    }

    private void Replace_Click(object sender, RoutedEventArgs e) { Action = SelectedTextAction.ReplaceText; DialogResult = true; }
    private void Highlight_Click(object sender, RoutedEventArgs e) { Action = SelectedTextAction.HighlightOnly; DialogResult = true; }
    private void Copy_Click(object sender, RoutedEventArgs e) { Action = SelectedTextAction.CopyOnly; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) { Action = SelectedTextAction.Cancel; DialogResult = false; }
}
