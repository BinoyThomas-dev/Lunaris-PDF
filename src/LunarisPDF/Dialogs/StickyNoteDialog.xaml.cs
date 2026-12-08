using System.Windows;
using System.Windows.Controls;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class StickyNoteDialog : Window
{
    public string AuthorName => AuthorBox.Text.Trim();
    public string NoteText => NoteBox.Text.Trim();
    public string Corner => (CornerCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Top-Right";
    public StickyNoteDialog() { InitializeComponent(); SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this); Loaded += (_, _) => NoteBox.Focus(); }
    private void Confirm_Click(object sender, RoutedEventArgs e) { if (string.IsNullOrWhiteSpace(NoteText)) return; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
