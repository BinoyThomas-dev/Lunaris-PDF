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
        VersionText.Text = $"Version {App.CurrentVersion} • Windows x64";
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void OpenRepo_Click(object sender, RoutedEventArgs e) => SecurityService.OpenTrustedUrl(App.RepoUrl);

    private void OpenChangelog_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new WhatsNewDialog { Owner = this };
        dlg.ShowDialog();
    }

    private void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        RequestUpdateCheck = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
