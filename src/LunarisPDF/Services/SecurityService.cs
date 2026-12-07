using System.Diagnostics;
using System.IO;
using System.Text;

namespace LunarisPDF.Services;

public sealed record PdfValidationResult(bool IsValid, string Message, bool IsLargeFile = false);

public static class SecurityService
{
    private const long LargeFileThresholdBytes = 250L * 1024 * 1024; // 250 MB

    private static readonly string[] AllowedUrlPrefixes =
    {
        "https://github.com/BinoyThomas-dev/",
        "https://api.github.com/repos/BinoyThomas-dev/LunarisPDF"
    };

    /// <summary>
    /// Validates canonical file path, checks file existence, and verifies PDF magic header (%PDF-).
    /// </summary>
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

    /// <summary>
    /// Creates a private per-user temporary file path (avoiding shared temp races).
    /// </summary>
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
        catch
        {
            // Ignore locked cleanup failures
        }
    }

    public static void AtomicReplaceFile(string tempSource, string targetDestination)
    {
        File.Copy(tempSource, targetDestination, overwrite: true);
    }

    /// <summary>
    /// Opens only strictly allowlisted HTTPS GitHub URLs to prevent arbitrary URI execution.
    /// </summary>
    public static void OpenTrustedUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;

        bool allowed = AllowedUrlPrefixes.Any(prefix =>
            url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (!allowed) return;

        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
    }
}
