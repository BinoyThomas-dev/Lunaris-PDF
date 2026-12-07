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
            if (string.IsNullOrWhiteSpace(filePath))
                return new PdfValidationResult(false, "File path is empty.");

            string fullPath = Path.GetFullPath(filePath);
            if (!File.Exists(fullPath))
                return new PdfValidationResult(false, "File does not exist.");

            var info = new FileInfo(fullPath);
            if (info.Length < 8)
                return new PdfValidationResult(false, "File is too small to be a valid PDF document.");

            byte[] header = new byte[5];
            using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int read = fs.Read(header, 0, header.Length);
                if (read < 5 || Encoding.ASCII.GetString(header) != "%PDF-")
                    return new PdfValidationResult(false, "Security check blocked this file: invalid PDF header signature.");
            }

            return new PdfValidationResult(true, "Valid PDF", info.Length > LargeFileThresholdBytes);
        }
        catch (Exception ex)
        {
            return new PdfValidationResult(false, $"Could not verify PDF file: {ex.Message}");
        }
    }

    public static string CreatePrivateTempPdfPath()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LunarisPDF",
            "tmp");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"lunaris_{Guid.NewGuid():N}.pdf");
    }

    public static void SafeDeleteFile(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    public static void AtomicReplaceFile(string tempSource, string targetDestination)
    {
        File.Copy(tempSource, targetDestination, overwrite: true);
    }

    public static void OpenTrustedUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        if (!AllowedUrlPrefixes.Any(prefix => url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) return;

        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }
}
