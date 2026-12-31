using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

[assembly: InternalsVisibleTo("CrmApp.Tests")]

namespace CrmApp.Services;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string ReleasePageUrl,
    string? DownloadUrl,
    bool IsInstaller = false);

public sealed class UpdateChecker
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CrmApp", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(
        string owner,
        string repo,
        CancellationToken ct = default)
    {
        var current = GetCurrentVersion();
        var url = $"https://api.github.com/repos/{owner}/{repo}/releases/latest";

        using var response = await Http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        var root = doc.RootElement;
        var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
        var pageUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? "" : "";

        string? installerUrl = null;
        string? zipUrl = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (!asset.TryGetProperty("browser_download_url", out var dlProp))
                    continue;

                var candidate = dlProp.GetString();
                if (string.IsNullOrWhiteSpace(candidate))
                    continue;

                if (IsInstallerAsset(candidate))
                {
                    installerUrl ??= candidate;
                }
                else if (candidate.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    zipUrl ??= candidate;
                }
            }
        }

        var downloadUrl = installerUrl ?? zipUrl;
        var isInstaller = installerUrl is not null;

        var latest = ParseVersion(tag);
        var hasUpdate = latest is not null && current is not null && latest > current;

        return new UpdateCheckResult(
            UpdateAvailable: hasUpdate,
            CurrentVersion: current?.ToString() ?? "0.0.0",
            LatestVersion: latest?.ToString() ?? tag.TrimStart('v'),
            ReleasePageUrl: pageUrl,
            DownloadUrl: downloadUrl,
            IsInstaller: isInstaller);
    }

    internal static bool IsInstallerAsset(string urlOrFileName)
    {
        if (!urlOrFileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return false;

        var lower = urlOrFileName.ToLowerInvariant();
        return lower.Contains("setup") || lower.Contains("installer");
    }

    private static Version? GetCurrentVersion()
    {
        var asm = Assembly.GetEntryAssembly();
        var info = asm?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var clean = info.Split('+', '-')[0];
            if (Version.TryParse(clean, out var vInfo))
                return vInfo;
        }
        return asm?.GetName().Version;
    }

    internal static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        var clean = tag.Trim().TrimStart('v', 'V').Split('+', '-')[0];
        return Version.TryParse(clean, out var v) ? v : null;
    }

    internal static bool IsUpdateAvailable(string? currentTag, string? latestTag)
    {
        var current = ParseVersion(currentTag);
        var latest = ParseVersion(latestTag);
        return latest is not null && current is not null && latest > current;
    }
}