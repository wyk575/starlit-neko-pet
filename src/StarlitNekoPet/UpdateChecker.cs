using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace StarlitNekoPet;

public sealed record UpdateCheckResult(
    bool Success,
    bool HasUpdate,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string? DownloadUrl,
    string? Summary,
    string? ErrorMessage);

public static class UpdateChecker
{
    public const string ReleasesPageUrl = "https://github.com/wyk575/starlit-neko-pet/releases";
    private const string LatestApiUrl = "https://api.github.com/repos/wyk575/starlit-neko-pet/releases/latest";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    public static string CurrentVersionText => GetCurrentVersionText();

    private static string GetCurrentVersionText()
    {
        var asm = Assembly.GetExecutingAssembly();
        string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plusIdx = info.IndexOf('+');
            string clean = plusIdx > 0 ? info[..plusIdx] : info;
            clean = clean.Trim();
            if (clean.Length > 0)
                return clean.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? $"v{clean[1..]}" : $"v{clean}";
        }

        Version? v = asm.GetName().Version;
        if (v != null)
            return $"v{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";

        return "v1.0.0";
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        string current = CurrentVersionText;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestApiUrl);
            req.Headers.UserAgent.ParseAdd($"StarlitNekoPet/{current.TrimStart('v', 'V')}");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    Success: false,
                    HasUpdate: false,
                    CurrentVersion: current,
                    LatestVersion: current,
                    ReleaseUrl: ReleasesPageUrl,
                    DownloadUrl: null,
                    Summary: null,
                    ErrorMessage: $"GitHub 返回状态码 {(int)resp.StatusCode}，请稍后再试。");
            }

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string latestTag = root.TryGetProperty("tag_name", out var tagEl) && tagEl.ValueKind == JsonValueKind.String
                ? (tagEl.GetString() ?? current).Trim()
                : current;
            if (!latestTag.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                latestTag = $"v{latestTag}";

            string releaseUrl = root.TryGetProperty("html_url", out var urlEl) && urlEl.ValueKind == JsonValueKind.String
                ? (urlEl.GetString() ?? ReleasesPageUrl)
                : ReleasesPageUrl;

            string? summary = null;
            if (root.TryGetProperty("body", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String)
            {
                string raw = (bodyEl.GetString() ?? string.Empty).Replace("\r\n", "\n").Trim();
                if (raw.Length > 0)
                    summary = raw.Length > 320 ? $"{raw[..320].TrimEnd()}…" : raw;
            }

            string? downloadUrl = null;
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) && nEl.ValueKind == JsonValueKind.String
                        ? (nEl.GetString() ?? string.Empty)
                        : string.Empty;
                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        && asset.TryGetProperty("browser_download_url", out var dlEl)
                        && dlEl.ValueKind == JsonValueKind.String)
                    {
                        downloadUrl = dlEl.GetString();
                        break;
                    }
                }
            }

            bool hasUpdate = IsNewerVersion(latestTag, current);
            return new UpdateCheckResult(
                Success: true,
                HasUpdate: hasUpdate,
                CurrentVersion: current,
                LatestVersion: latestTag,
                ReleaseUrl: releaseUrl,
                DownloadUrl: downloadUrl,
                Summary: summary,
                ErrorMessage: null);
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult(
                Success: false,
                HasUpdate: false,
                CurrentVersion: current,
                LatestVersion: current,
                ReleaseUrl: ReleasesPageUrl,
                DownloadUrl: null,
                Summary: null,
                ErrorMessage: "连接 GitHub 超时，可能是网络波动或未开启代理。");
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult(
                Success: false,
                HasUpdate: false,
                CurrentVersion: current,
                LatestVersion: current,
                ReleaseUrl: ReleasesPageUrl,
                DownloadUrl: null,
                Summary: null,
                ErrorMessage: "无法连接到 GitHub，请检查网络或代理设置。");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                Success: false,
                HasUpdate: false,
                CurrentVersion: current,
                LatestVersion: current,
                ReleaseUrl: ReleasesPageUrl,
                DownloadUrl: null,
                Summary: null,
                ErrorMessage: ex.Message);
        }
    }

    private static bool IsNewerVersion(string latest, string current)
    {
        if (TryParseSemVer(latest, out var latestVer) && TryParseSemVer(current, out var currentVer))
            return latestVer > currentVer;
        return false;
    }

    private static bool TryParseSemVer(string raw, out Version result)
    {
        result = new Version(0, 0, 0);
        string s = raw.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(['-', '+']);
        if (cut > 0) s = s[..cut];

        string[] parts = s.Split('.');
        if (parts.Length == 1) s = $"{parts[0]}.0.0";
        else if (parts.Length == 2) s = $"{parts[0]}.{parts[1]}.0";
        else if (parts.Length > 3) s = $"{parts[0]}.{parts[1]}.{parts[2]}";

        return Version.TryParse(s, out Version? parsed) && parsed != null && (result = parsed) != null;
    }
}
