using System.Net.Http;
using System.Text.Json;

namespace LunarisPDF.Services;

public sealed record UpdateInfo(bool IsUpdateAvailable, string LatestVersion, string ReleaseNotes, string DownloadPageUrl);

public sealed class UpdateService
{
    private const string LatestReleaseApi = "https://api.github.com/repos/BinoyThomas-dev/LunarisPDF/releases/latest";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    static UpdateService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"LunarisPDF/{App.CurrentVersion} (+https://github.com/BinoyThomas-dev/LunarisPDF)");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<UpdateInfo?> CheckForUpdatesAsync()
    {
        // Microsoft Store installs receive automatic silent background updates from Windows Store.
        // Never prompt Store users to download standalone GitHub installers.
        if (StoreEnvironmentService.IsMicrosoftStoreInstall)
            return null;

        try
        {
            using var response = await Http.GetAsync(LatestReleaseApi);
            if (!response.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "";
            string htmlUrl = root.TryGetProperty("html_url", out var u) ? (u.GetString() ?? App.ReleasesUrl) : App.ReleasesUrl;
            string body = root.TryGetProperty("body", out var b) ? (b.GetString() ?? "") : "";

            if (!htmlUrl.StartsWith("https://github.com/BinoyThomas-dev/LunarisPDF/", StringComparison.OrdinalIgnoreCase))
                htmlUrl = App.ReleasesUrl;

            string cleanLatest = tag.TrimStart('v', 'V');
            if (Version.TryParse(cleanLatest, out var latestVer) && Version.TryParse(App.CurrentVersion, out var currentVer))
                return new UpdateInfo(latestVer > currentVer, cleanLatest, body, htmlUrl);
        }
        catch { }
        return null;
    }
}
