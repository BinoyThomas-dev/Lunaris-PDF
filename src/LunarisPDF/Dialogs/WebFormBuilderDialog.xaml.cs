using System.Windows;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class WebFormBuilderDialog : Window
{
    public string FormTitle => TitleBox.Text.Trim();
    public string[] FieldLabels => FieldsBox.Text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public WebFormBuilderDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
