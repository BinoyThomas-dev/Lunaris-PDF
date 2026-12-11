using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Services;

namespace LunarisPDF.Dialogs;

public partial class AboutDialog : Window
{
    public bool RequestUpdateCheck { get; private set; }
    public AboutDialog()
    {
        InitializeComponent();
        VersionText.Text = $"Version {App.CurrentVersion} \u2022 Windows x64 \u2022 {StoreEnvironmentService.EditionLabel}";
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindowTheme(this, App.CurrentTheme == Models.AppThemeMode.Dark);
    }
    private void OpenRepo_Click(object sender, RoutedEventArgs e) => SecurityService.OpenTrustedUrl(App.RepoUrl);
    private void OpenChangelog_Click(object sender, RoutedEventArgs e) => new WhatsNewDialog { Owner = this }.ShowDialog();
    private void CheckUpdate_Click(object sender, RoutedEventArgs e) { RequestUpdateCheck = true; Close(); }
    private void BuyCoffee_Click(object sender, RoutedEventArgs e) => SecurityService.OpenTrustedUrl(App.SupportUrl);
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
