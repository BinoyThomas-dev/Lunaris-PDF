using System.IO;
using System.Windows;

namespace LunarisPDF;

public partial class App : System.Windows.Application
{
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
    }
}
