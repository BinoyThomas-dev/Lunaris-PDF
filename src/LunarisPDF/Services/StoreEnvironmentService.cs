using System.Runtime.InteropServices;
using System.Text;

namespace LunarisPDF.Services;

/// <summary>
/// Detects whether Lunaris PDF is running as a Microsoft Store (MSIX) package
/// and exposes hardware capability hints for low-spec PC optimization.
/// </summary>
public static class StoreEnvironmentService
{
    private const int AppModelErrorNoPackage = 15700;
    private const int ErrorInsufficientBuffer = 122;

    public const string StoreProductId = "9N8MSSNG3BCF";
    public const string StoreProductUri = "ms-windows-store://pdp/?productid=9N8MSSNG3BCF";

    private static readonly Lazy<bool> _isStoreInstall = new(DetectMsixPackageIdentity);
    private static readonly Lazy<bool> _isLowMemory = new(DetectLowMemoryHardware);

    /// <summary>
    /// True when installed via Microsoft Store / MSIX package identity.
    /// In this mode, Windows Store manages silent background updates automatically.
    /// </summary>
    public static bool IsMicrosoftStoreInstall => _isStoreInstall.Value;

    /// <summary>
    /// True on PCs with less than 6 GB of total available memory or <= 2 CPU cores,
    /// enabling conservative render DPI caps and smaller bitmap caches.
    /// </summary>
    public static bool IsLowHardwareMachine => _isLowMemory.Value;

    public static string EditionLabel => IsMicrosoftStoreInstall
        ? "Microsoft Store Edition (Auto-Updates Enabled)"
        : "Standalone Edition (GitHub Releases)";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, StringBuilder? packageFullName);

    private static bool DetectMsixPackageIdentity()
    {
        try
        {
            uint length = 0;
            int result = GetCurrentPackageFullName(ref length, null);
            return result == 0 || result == ErrorInsufficientBuffer;
        }
        catch
        {
            return false;
        }
    }

    private static bool DetectLowMemoryHardware()
    {
        try
        {
            long totalBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            bool lowRam = totalBytes > 0 && totalBytes < 6L * 1024 * 1024 * 1024;
            bool lowCpu = Environment.ProcessorCount <= 2;
            return lowRam || lowCpu;
        }
        catch
        {
            return false;
        }
    }
}
