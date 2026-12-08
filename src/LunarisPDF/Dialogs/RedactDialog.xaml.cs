using System.Windows;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class RedactDialog : Window
{
    public double TopPercent => double.TryParse(TopBox.Text, out double v) ? v : 30;
    public double HeightPercent => double.TryParse(HeightBox.Text, out double v) ? v : 10;

    public RedactDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
