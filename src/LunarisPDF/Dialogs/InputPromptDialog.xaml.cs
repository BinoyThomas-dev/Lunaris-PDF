using System.Windows;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class InputPromptDialog : Window
{
    public string ResponseText => ValueBox.Text.Trim();

    public InputPromptDialog(string title, string prompt, string defaultValue = "")
    {
        InitializeComponent();
        Title = title;
        PromptLabel.Text = prompt;
        ValueBox.Text = defaultValue;
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
        Loaded += (_, _) => { ValueBox.Focus(); ValueBox.SelectAll(); };
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
