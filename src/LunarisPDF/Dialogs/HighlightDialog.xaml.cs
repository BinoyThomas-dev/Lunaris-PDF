using System.Windows;
using System.Windows.Controls;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class HighlightDialog : Window
{
    public string SelectedColor => (ColorCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Yellow";
    public double VerticalPercent => double.TryParse(PosBox.Text, out double v) ? v : 25;

    public HighlightDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
