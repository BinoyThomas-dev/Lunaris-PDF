using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Models;

namespace LunarisPDF.Dialogs;

public partial class SignatureTrackerDialog : Window
{
    private readonly AppSettings _settings;
    private readonly string _currentDocName;
    private readonly ObservableCollection<SignatureRequestRecord> _items = new();

    public SignatureTrackerDialog(AppSettings settings, string currentDocName)
    {
        InitializeComponent();
        _settings = settings;
        _currentDocName = string.IsNullOrWhiteSpace(currentDocName) ? "Document.pdf" : currentDocName;
        RequestsList.ItemsSource = _items;
        RefreshList();
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void RefreshList()
    {
        _items.Clear();
        foreach (var r in _settings.SignatureRequests) _items.Add(r);
    }

    private void AddRequest_Click(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        string email = EmailBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email))
        {
            System.Windows.MessageBox.Show("Enter recipient name and email.", "Signature Tracker", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!LunarisPDF.Services.SecurityService.IsValidEmailAddress(email))
        {
            System.Windows.MessageBox.Show("Please enter a valid recipient email address.", "Security Check", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var rec = new SignatureRequestRecord { DocumentName = _currentDocName, RecipientName = name, RecipientEmail = email, Status = "Sent" };
        _settings.SignatureRequests.Insert(0, rec);
        _settings.Save();
        RefreshList();
        NameBox.Clear(); EmailBox.Clear();

        try
        {
            string subject = Uri.EscapeDataString($"Signature Request: {_currentDocName}");
            string body = Uri.EscapeDataString($"Hi {name},\n\nPlease review and sign the attached PDF ({_currentDocName}) and return it.\n\nSent via Lunaris PDF.");
            Process.Start(new ProcessStartInfo { FileName = $"mailto:{Uri.EscapeDataString(email)}?subject={subject}&body={body}", UseShellExecute = true });
        }
        catch { }
    }

    private void MarkSigned_Click(object sender, RoutedEventArgs e)
    {
        if (RequestsList.SelectedItem is not SignatureRequestRecord rec) return;
        rec.Status = "Signed";
        rec.UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        _settings.Save();
        RefreshList();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (RequestsList.SelectedItem is not SignatureRequestRecord rec) return;
        _settings.SignatureRequests.Remove(rec);
        _settings.Save();
        RefreshList();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
