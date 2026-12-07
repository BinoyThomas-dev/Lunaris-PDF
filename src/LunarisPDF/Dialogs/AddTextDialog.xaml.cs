using System.Windows;
using System.Windows.Controls;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class AddTextDialog : Window
{
    public string TextValue => TxtContent.Text.Trim();
    public double FontSizeValue => double.TryParse(TxtSize.Text, out double s) ? s : 14;
    public string SelectedColor => (ColorCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Black";
    public string SelectedPosition => (PosCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Top";

    public AddTextDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
        Loaded += (_, _) => TxtContent.Focus();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TextValue))
        {
            System.Windows.MessageBox.Show("Please enter text to stamp.", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
