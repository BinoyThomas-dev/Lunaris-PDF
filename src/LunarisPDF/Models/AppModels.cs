using System.IO;
using System.Text.Json;

namespace LunarisPDF.Models;

public enum ReadingMode
{
    Daylight,
    Sepia,
    SmartDark,
    InkSaver
}

public sealed class DocumentSessionItem
{
    public string FilePath { get; set; } = string.Empty;
    public int CurrentPage { get; set; } = 1;
    public double Zoom { get; set; } = 1.0;
}

public sealed class AppSettings
{
    public ReadingMode ReadingMode { get; set; } = ReadingMode.Daylight;
    public bool ShowThumbnails { get; set; } = true;
    public bool ShowToolsPanel { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
    public string LastSeenVersion { get; set; } = string.Empty;
    public List<DocumentSessionItem> LastOpenTabs { get; set; } = new();

    private static string SettingsPath
    {
        get
        {
            string portablePath = Path.Combine(AppContext.BaseDirectory, "settings.json");
            try
            {
                string probe = Path.Combine(AppContext.BaseDirectory, ".write_test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return portablePath;
            }
            catch
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "LunarisPDF");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.json");
            }
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            // Fall back to safe defaults
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignore write failure on read-only media
        }
    }
}

public sealed class DocumentTabState
{
    public string FilePath { get; set; } = string.Empty;
    public string Title => Path.GetFileName(FilePath);
    public long FileSizeBytes { get; set; }
    public int PageCount { get; set; }
    public int CurrentPage { get; set; } = 1;
    public double Zoom { get; set; } = 1.0;
}
