using System.IO;
using System.Windows;

namespace LunarisPDF;

public partial class App : System.Windows.Application
{
    public const string CurrentVersion = "1.1.0";
    public const string PublisherName = "Blue Moon Foundation";
    public const string DeveloperName = "Binoy Thomas";
    public const string RepoUrl = "https://github.com/BinoyThomas-dev/LunarisPDF";
    public const string ReleasesUrl = "https://github.com/BinoyThomas-dev/LunarisPDF/releases";

    private void Application_Startup(object sender, StartupEventArgs e)
    {
        var mainWindow = new MainWindow();
        mainWindow.Show();

        if (e.Args.Length > 0)
        {
            foreach (var arg in e.Args)
            {
                if (File.Exists(arg) && Path.GetExtension(arg).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    mainWindow.OpenPdfFile(arg);
                }
            }
        }
        else
        {
            mainWindow.RestorePreviousSession();
        }

        mainWindow.RunPostStartupChecks();
    }
}
