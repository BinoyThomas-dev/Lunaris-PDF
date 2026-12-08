using System.Diagnostics;
using System.IO;
using System.Text;

namespace LunarisPDF.Services;

public sealed record PdfValidationResult(bool IsValid, string Message, bool IsLargeFile = false);

public static class SecurityService
{
    private const long LargeFileThresholdBytes = 250L * 1024 * 1024;
    private static readonly string[] AllowedUrlPrefixes =
    {
        "https://github.com/BinoyThomas-dev/",
        "https://api.github.com/repos/BinoyThomas-dev/LunarisPDF"
    };

    public static PdfValidationResult ValidatePdfFile(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath)) return new PdfValidationResult(false, "File path is empty.");
            string fullPath = Path.GetFullPath(filePath);
            if (!File.Exists(fullPath)) return new PdfValidationResult(false, "File does not exist.");

            var info = new FileInfo(fullPath);
            if (info.Length < 8) return new PdfValidationResult(false, "File is too small to be a valid PDF.");

            byte[] header = new byte[5];
            using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Read(header, 0, 5) < 5 || Encoding.ASCII.GetString(header) != "%PDF-")
                    return new PdfValidationResult(false, "Security check blocked this file: invalid %PDF- header.");
            }
            return new PdfValidationResult(true, "Valid PDF", info.Length > LargeFileThresholdBytes);
        }
        catch (Exception ex) { return new PdfValidationResult(false, $"Could not verify PDF: {ex.Message}"); }
    }

    public static string CreatePrivateTempPdfPath()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LunarisPDF", "tmp");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"lunaris_{Guid.NewGuid():N}.pdf");
    }

    public static void SafeDeleteFile(string path)
    {
        try { if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path); } catch { }
    }

    public static PdfValidationResult ValidateImageFile(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath)) return new PdfValidationResult(false, "Image path is empty.");
            string fullPath = Path.GetFullPath(filePath);
            if (!File.Exists(fullPath)) return new PdfValidationResult(false, "Image file does not exist.");
            var info = new FileInfo(fullPath);
            if (info.Length < 8 || info.Length > 50L * 1024 * 1024)
                return new PdfValidationResult(false, "Image file is empty or exceeds the 50 MB safety limit.");

            byte[] h = new byte[4];
            using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                if (fs.Read(h, 0, 4) < 4) return new PdfValidationResult(false, "Unreadable image file.");

            bool isPng = h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47;
            bool isJpg = h[0] == 0xFF && h[1] == 0xD8;
            bool isBmp = h[0] == 0x42 && h[1] == 0x4D;
            if (!isPng && !isJpg && !isBmp)
                return new PdfValidationResult(false, "Security check blocked this file: unsupported or invalid image signature.");
            return new PdfValidationResult(true, "Valid image");
        }
        catch (Exception ex) { return new PdfValidationResult(false, $"Could not verify image: {ex.Message}"); }
    }

    public static bool IsValidEmailAddress(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254) return false;
        if (email.Any(c => char.IsControl(c) || c == '?' || c == '&' || c == '/' || c == '\\' || c == ' ')) return false;
        try
        {
            var addr = new System.Net.Mail.MailAddress(email);
            return addr.Address.Equals(email, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static void CleanupStaleTempFiles()
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LunarisPDF", "tmp");
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir, "lunaris_*"))
            {
                try
                {
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromMinutes(30))
                        File.Delete(f);
                }
                catch { }
            }
        }
        catch { }
    }

    public static void AtomicReplaceFile(string tempSource, string targetDestination)
    {
        try { File.Move(tempSource, targetDestination, overwrite: true); }
        catch { File.Copy(tempSource, targetDestination, overwrite: true); }
    }

    public static void OpenTrustedUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        if (!AllowedUrlPrefixes.Any(p => url.StartsWith(p, StringComparison.OrdinalIgnoreCase))) return;
        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }
}
