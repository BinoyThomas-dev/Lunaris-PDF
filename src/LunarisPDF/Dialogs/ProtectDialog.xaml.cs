using System.Windows;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class ProtectDialog : Window
{
    public string Password { get; private set; } = string.Empty;
    public bool AllowPrint => ChkAllowPrint.IsChecked == true;
    public bool AllowCopy => ChkAllowCopy.IsChecked == true;

    public ProtectDialog()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
        Loaded += (_, _) => PassBox.Focus();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(PassBox.Password))
        {
            System.Windows.MessageBox.Show("Please enter a password.", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (PassBox.Password != ConfirmBox.Password)
        {
            System.Windows.MessageBox.Show("Passwords do not match.", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Password = PassBox.Password;
        PassBox.Clear();
        ConfirmBox.Clear();
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        PassBox.Clear();
        ConfirmBox.Clear();
        DialogResult = false;
    }
}
