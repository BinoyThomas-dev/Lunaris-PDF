using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Services;

namespace LunarisPDF.Dialogs;

public partial class SupportCoffeeDialog : Window
{
    public bool DontShowAgain { get; private set; }
    public bool RemindLater { get; private set; }

    public SupportCoffeeDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindowTheme(this, App.CurrentTheme == Models.AppThemeMode.Dark);
    }

    private void Donate_Click(object sender, RoutedEventArgs e)
    {
        SecurityService.OpenTrustedUrl(App.SupportUrl);
        DontShowAgain = true;
        Close();
    }

    private void DontShowAgain_Click(object sender, RoutedEventArgs e)
    {
        DontShowAgain = true;
        Close();
    }

    private void RemindLater_Click(object sender, RoutedEventArgs e)
    {
        RemindLater = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
