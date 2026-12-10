using System.Windows;
using System.Windows.Controls;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class CreatePdfDialog : Window
{
    public string DocTitle => TitleBox.Text.Trim();
    public string DocAuthor => AuthorBox.Text.Trim();
    public string DocBody => BodyBox.Text;
    public string SelectedPageSize => (PageSizeBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "A4";
    public string SelectedFont => (FontBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Arial";

    public CreatePdfDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
        Loaded += (_, _) => BodyBox.Focus();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
