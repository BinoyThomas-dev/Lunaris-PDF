using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LunarisPDF.Services;

/// <summary>
/// Manages optional local offline AutoSave recovery snapshots in %LocalAppData%\LunarisPDF\autosave.
/// </summary>
public static class AutoSaveService
{
    public static string AutoSaveDirectory
    {
        get
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LunarisPDF", "autosave");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string? SaveLocalSnapshot(string activePdfPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(activePdfPath) || !File.Exists(activePdfPath)) return null;
            string fullSource = Path.GetFullPath(activePdfPath);
            string stem = Path.GetFileNameWithoutExtension(fullSource);
            string safeStem = string.Concat(stem.Split(Path.GetInvalidFileNameChars())).Trim('.', ' ');
            if (string.IsNullOrWhiteSpace(safeStem)) safeStem = "document";
            if (safeStem.Length > 64) safeStem = safeStem[..64];

            byte[] hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(fullSource.ToLowerInvariant()));
            string shortHash = Convert.ToHexString(hashBytes)[..8].ToLowerInvariant();

            string baseDir = Path.GetFullPath(AutoSaveDirectory);
            string dest = Path.GetFullPath(Path.Combine(baseDir, $"{safeStem}_{shortHash}.autosave.pdf"));
            if (!dest.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase)) return null;

            string tmp = dest + ".tmp";
            File.Copy(fullSource, tmp, overwrite: true);
            SecurityService.AtomicReplaceFile(tmp, dest);
            return dest;
        }
        catch { return null; }
    }

    public static void CleanupOldSnapshots()
    {
        try
        {
            if (!Directory.Exists(AutoSaveDirectory)) return;
            foreach (var f in Directory.GetFiles(AutoSaveDirectory, "*.autosave.pdf"))
            {
                try
                {
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(7))
                        File.Delete(f);
                }
                catch { }
            }
        }
        catch { }
    }
}
