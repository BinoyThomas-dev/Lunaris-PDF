using System.IO;
using System.Windows;
using LunarisPDF.Helpers;
using LunarisPDF.Models;

namespace LunarisPDF;

public partial class App : System.Windows.Application
{
    public static bool IsDarkTheme { get; private set; } = true;
    public static AppThemeMode CurrentTheme => IsDarkTheme ? AppThemeMode.Dark : AppThemeMode.Light;

    public static string CurrentVersion
    {
        get
        {
            var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "1.6.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
    public const string PublisherName = "Blue Moon Foundation";
    public const string DeveloperName = "Binoy Thomas";
    public const string SupportUrl = "https://wise.com/pay/business/binoythomas";
    public const string RepoUrl = "https://github.com/BinoyThomas-dev/LunarisPDF";
    public const string ReleasesUrl = "https://github.com/BinoyThomas-dev/LunarisPDF/releases";

    public static void ApplyTheme(AppThemeMode theme)
    {
        IsDarkTheme = theme == AppThemeMode.Dark;
        if (Current?.Resources?.MergedDictionaries is { Count: > 0 } dicts)
        {
            var uri = new Uri(IsDarkTheme ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml", UriKind.Relative);
            dicts[0] = new ResourceDictionary { Source = uri };
        }
        if (Current != null)
        {
            foreach (Window w in Current.Windows)
                WindowsThemeHelper.ApplyWindowTheme(w, IsDarkTheme);
        }
    }

    private void Application_Startup(object sender, StartupEventArgs e)
    {
        var settings = AppSettings.Load();
        ApplyTheme(settings.Theme);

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
