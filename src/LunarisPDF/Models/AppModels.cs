using System.IO;
using System.Text.Json;

namespace LunarisPDF.Models;

public enum ReadingMode { Daylight, Sepia, SmartDark, InkSaver }
public enum AppThemeMode { Dark, Light }

public sealed class DocumentSessionItem
{
    public string FilePath { get; set; } = string.Empty;
    public int CurrentPage { get; set; } = 1;
    public double Zoom { get; set; } = 1.0;
}

public sealed class SignatureRequestRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string DocumentName { get; set; } = string.Empty;
    public string RecipientName { get; set; } = string.Empty;
    public string RecipientEmail { get; set; } = string.Empty;
    public string Status { get; set; } = "Sent";
    public string UpdatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    public string Summary => $"[{Status}] {DocumentName} \u2014 {RecipientName} ({RecipientEmail}) \u2022 {UpdatedAt}";
}

public sealed class AppSettings
{
    public AppThemeMode Theme { get; set; } = AppThemeMode.Dark;
    public ReadingMode ReadingMode { get; set; } = ReadingMode.Daylight;
    public bool TwoPageView { get; set; } = false;
    public bool ShowThumbnails { get; set; } = true;
    public bool ShowToolsPanel { get; set; } = false;
    public bool AutoCheckUpdates { get; set; } = true;
    public bool RestoreSessionOnStartup { get; set; } = true;
    public bool AutoSaveEnabled { get; set; } = true;
    public int AutoSaveIntervalMinutes { get; set; } = 2;
    public string LastSeenVersion { get; set; } = string.Empty;
    public string FirstLaunchUtc { get; set; } = string.Empty;
    public bool SupportPromptDismissed { get; set; } = false;
    public string SupportPromptSnoozedUntilUtc { get; set; } = string.Empty;
    public bool DefaultPdfPromptShown { get; set; } = false;
    public List<string> RecentFiles { get; set; } = new();
    public List<DocumentSessionItem> LastOpenTabs { get; set; } = new();
    public List<SignatureRequestRecord> SignatureRequests { get; set; } = new();

    public void RecordRecentFile(string filePath)
    {
        RecentFiles.RemoveAll(f => f.Equals(filePath, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, filePath);
        if (RecentFiles.Count > 12) RecentFiles.RemoveRange(12, RecentFiles.Count - 12);
    }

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
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LunarisPDF");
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
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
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

public sealed record PdfMetadataInfo(
    string FileName, string FullPath, long FileSizeBytes, int PageCount,
    string PdfVersion, string Title, string Author, string Creator, string Subject);
