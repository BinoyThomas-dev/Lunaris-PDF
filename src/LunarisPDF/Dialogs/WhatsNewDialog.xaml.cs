using System.Windows;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class WhatsNewDialog : Window
{
    public WhatsNewDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
