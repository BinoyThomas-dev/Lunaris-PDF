using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Models;

namespace LunarisPDF.Dialogs;

public partial class PreferencesDialog : Window
{
    private readonly AppSettings _settings;
    public bool RecentCleared { get; private set; }

    public PreferencesDialog(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        ChkRestoreSession.IsChecked = settings.RestoreSessionOnStartup;
        ChkTwoPage.IsChecked = settings.TwoPageView;
        ChkAutoUpdates.IsChecked = settings.AutoCheckUpdates;
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void ClearRecent_Click(object sender, RoutedEventArgs e)
    {
        _settings.RecentFiles.Clear();
        RecentCleared = true;
        System.Windows.MessageBox.Show("Recent files history cleared.", "Preferences", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _settings.RestoreSessionOnStartup = ChkRestoreSession.IsChecked == true;
        _settings.TwoPageView = ChkTwoPage.IsChecked == true;
        _settings.AutoCheckUpdates = ChkAutoUpdates.IsChecked == true;
        _settings.Save();
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
