using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Services;

namespace LunarisPDF.Dialogs;

public partial class OptimizeDialog : Window
{
    public OptimizationPreset SelectedPreset { get; private set; } = OptimizationPreset.LosslessStructural;

    public OptimizeDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        SelectedPreset = RbBalanced.IsChecked == true ? OptimizationPreset.Balanced150Dpi
                       : RbScreen.IsChecked == true ? OptimizationPreset.Screen96Dpi
                       : RbPrint.IsChecked == true ? OptimizationPreset.Print300Dpi
                       : OptimizationPreset.LosslessStructural;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
