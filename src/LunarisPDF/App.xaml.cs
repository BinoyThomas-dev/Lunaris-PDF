using System.IO;
using System.Windows;

namespace LunarisPDF;

public partial class App : System.Windows.Application
{
    public static string CurrentVersion
    {
        get
        {
            var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "1.3.2" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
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
                    mainWindow.OpenPdfFile(arg);
            }
        }
        else
        {
            mainWindow.RestorePreviousSession();
        }

        mainWindow.RunPostStartupChecks();
    }
}
