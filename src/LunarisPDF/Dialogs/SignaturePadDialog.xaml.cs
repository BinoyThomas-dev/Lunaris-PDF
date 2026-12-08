using System.IO;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LunarisPDF.Helpers;

namespace LunarisPDF.Dialogs;

public partial class SignaturePadDialog : Window
{
    public string SignatureImagePath { get; private set; } = string.Empty;
    public string SignerLabel => SignerNameBox.Text.Trim();

    public SignaturePadDialog()
    {
        InitializeComponent();
        SigCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = Colors.MidnightBlue,
            Width = 3.0,
            Height = 3.0,
            FitToCurve = true
        };
        SourceInitialized += (_, _) => WindowsThemeHelper.ApplyWindows11DarkChrome(this);
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => SigCanvas.Strokes.Clear();

    private void ImportPng_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images (*.png;*.jpg)|*.png;*.jpg" };
        if (dlg.ShowDialog() == true)
        {
            SignatureImagePath = dlg.FileName;
            DialogResult = true;
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (SigCanvas.Strokes.Count == 0)
        {
            System.Windows.MessageBox.Show("Draw your signature on the pad or click Import PNG.", "Lunaris PDF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int w = Math.Max(300, (int)SigCanvas.ActualWidth);
        int h = Math.Max(140, (int)SigCanvas.ActualHeight);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(SigCanvas);

        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LunarisPDF", "signatures");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"sig_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(path)) encoder.Save(fs);

        SignatureImagePath = path;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
