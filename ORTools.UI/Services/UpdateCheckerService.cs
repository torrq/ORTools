using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ORTools.Shared.Protocol;
using ORTools.Worker;

namespace ORTools.UI.Services;

/// <summary>
/// Checks the GitHub Releases API for newer versions of the application.
/// Supports Stable (/releases/latest) and Beta (/releases) channels, pre-release
/// semantic ordering, cleaned release notes, and SHA-256 asset digest extraction.
/// </summary>
public static partial class UpdateCheckerService
{
    private static readonly HttpClient _http = CreateHttpClient();
    private static UpdateResult? _cached;
    private static UpdateChannel? _cachedChannel;

    private const string LatestReleaseUrl = "https://api.github.com/repos/torrq/ORTools/releases/latest";
    private const string AllReleasesUrl = "https://api.github.com/repos/torrq/ORTools/releases?per_page=10";

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("ORTools", GetRawAssemblyVersion()));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static Task<UpdateResult> CheckAsync(bool forceRefresh = false)
        => CheckAsync(AppConfig.preRelease ? UpdateChannel.Beta : UpdateChannel.Stable, forceRefresh);

    /// <summary>
    /// Check for updates on the selected channel. Never throws — all errors return in <see cref="UpdateResult.ErrorMessage"/>.
    /// </summary>
    public static async Task<UpdateResult> CheckAsync(UpdateChannel channel, bool forceRefresh = false)
    {
        if (_cached != null && _cachedChannel == channel && !forceRefresh)
            return _cached;

        string currentDisplay = GetCurrentDisplayVersion();
        var currentParsed = ParseCurrentVersion();

        try
        {
            string url = channel == UpdateChannel.Beta ? AllReleasesUrl : LatestReleaseUrl;
            var response = await _http.GetAsync(url).ConfigureAwait(false);

            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden ||
                response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                return CacheAndReturn(channel, new UpdateResult(
                    IsUpdateAvailable: false,
                    CurrentVersion: currentDisplay,
                    LatestVersion: "",
                    ReleaseUrl: null,
                    ErrorMessage: "Rate limit reached. Try again later."));
            }

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return CacheAndReturn(channel, new UpdateResult(
                    IsUpdateAvailable: false,
                    CurrentVersion: currentDisplay,
                    LatestVersion: currentDisplay,
                    ReleaseUrl: "https://github.com/torrq/ORTools/releases",
                    ErrorMessage: null));
            }

            if (!response.IsSuccessStatusCode)
            {
                return CacheAndReturn(channel, new UpdateResult(
                    IsUpdateAvailable: false,
                    CurrentVersion: currentDisplay,
                    LatestVersion: "",
                    ReleaseUrl: null,
                    ErrorMessage: $"HTTP {(int)response.StatusCode}: {response.ReasonPhrase}"));
            }

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);

            JsonElement releaseEl;
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                if (!TrySelectBestRelease(doc.RootElement, out releaseEl))
                {
                    return CacheAndReturn(channel, new UpdateResult(
                        IsUpdateAvailable: false,
                        CurrentVersion: currentDisplay,
                        LatestVersion: currentDisplay,
                        ReleaseUrl: "https://github.com/torrq/ORTools/releases",
                        ErrorMessage: null));
                }
            }
            else
            {
                releaseEl = doc.RootElement;
            }

            var tagName = releaseEl.TryGetProperty("tag_name", out var tEl) ? (tEl.GetString() ?? "") : "";
            var htmlUrl = releaseEl.TryGetProperty("html_url", out var hEl) ? (hEl.GetString() ?? "") : "";
            var rawBody = releaseEl.TryGetProperty("body", out var bEl) ? bEl.GetString() : null;
            bool isGitHubPreRelease = releaseEl.TryGetProperty("prerelease", out var pEl) && pEl.ValueKind == JsonValueKind.True;

            string modeTag = ThemeService.ServerMode == 0 ? "MR" : "HR";
            string? assetZipUrl = null;
            string? assetSha256 = null;
            if (releaseEl.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                string? fallbackZipUrl = null;
                string? fallbackSha256 = null;
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string assetName = asset.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    if (assetName.EndsWith($"-{modeTag}.zip", StringComparison.OrdinalIgnoreCase))
                    {
                        if (asset.TryGetProperty("browser_download_url", out var urlEl))
                            assetZipUrl = urlEl.GetString();
                        if (asset.TryGetProperty("digest", out var dEl))
                            assetSha256 = NormalizeSha256(dEl.GetString());
                        break;
                    }
                    if (fallbackZipUrl == null && assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        if (asset.TryGetProperty("browser_download_url", out var urlEl))
                            fallbackZipUrl = urlEl.GetString();
                        if (asset.TryGetProperty("digest", out var dEl))
                            fallbackSha256 = NormalizeSha256(dEl.GetString());
                    }
                }
                if (assetZipUrl == null)
                {
                    assetZipUrl = fallbackZipUrl;
                    assetSha256 = fallbackSha256;
                }
            }

            string latestStr = StripVersionPrefix(tagName);
            if (!TryParseVersion(tagName, isGitHubPreRelease, out var latestParsed))
            {
                return CacheAndReturn(channel, new UpdateResult(
                    IsUpdateAvailable: false,
                    CurrentVersion: currentDisplay,
                    LatestVersion: latestStr,
                    ReleaseUrl: htmlUrl,
                    ErrorMessage: "Could not parse version."));
            }

            bool isNewer = latestParsed.CompareTo(currentParsed) > 0;
            string cleanedNotes = CleanReleaseNotes(rawBody);

            return CacheAndReturn(channel, new UpdateResult(
                IsUpdateAvailable: isNewer,
                CurrentVersion: currentDisplay,
                LatestVersion: latestStr,
                ReleaseUrl: htmlUrl,
                ErrorMessage: null,
                DownloadZipUrl: assetZipUrl,
                ReleaseNotes: cleanedNotes,
                DownloadSha256: assetSha256));
        }
        catch (TaskCanceledException)
        {
            return CacheAndReturn(channel, new UpdateResult(
                IsUpdateAvailable: false,
                CurrentVersion: currentDisplay,
                LatestVersion: "",
                ReleaseUrl: null,
                ErrorMessage: "Request timed out."));
        }
        catch (HttpRequestException ex)
        {
            return CacheAndReturn(channel, new UpdateResult(
                IsUpdateAvailable: false,
                CurrentVersion: currentDisplay,
                LatestVersion: "",
                ReleaseUrl: null,
                ErrorMessage: $"Network error: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return CacheAndReturn(channel, new UpdateResult(
                IsUpdateAvailable: false,
                CurrentVersion: currentDisplay,
                LatestVersion: "",
                ReleaseUrl: null,
                ErrorMessage: $"Error: {ex.Message}"));
        }
    }

    private static bool TrySelectBestRelease(JsonElement arrayEl, out JsonElement best)
    {
        best = default;
        ParsedVersion bestVer = default;
        bool found = false;

        foreach (var item in arrayEl.EnumerateArray())
        {
            if (item.TryGetProperty("draft", out var dEl) && dEl.ValueKind == JsonValueKind.True)
                continue;

            string tag = item.TryGetProperty("tag_name", out var tEl) ? (tEl.GetString() ?? "") : "";
            bool isPre = item.TryGetProperty("prerelease", out var pEl) && pEl.ValueKind == JsonValueKind.True;

            if (!TryParseVersion(tag, isPre, out var parsed))
                continue;

            if (!found || parsed.CompareTo(bestVer) > 0)
            {
                best = item;
                bestVer = parsed;
                found = true;
            }
        }

        return found;
    }

    private static UpdateResult CacheAndReturn(UpdateChannel channel, UpdateResult result)
    {
        _cachedChannel = channel;
        _cached = result;
        return result;
    }

    private static string GetRawAssemblyVersion()
    {
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        if (v == null) return "0.0";
        return StripVersionPrefix(v.Build > 0 ? v.ToString(3) : v.ToString(2));
    }

    private static string GetCurrentDisplayVersion()
    {
        string raw = GetRawAssemblyVersion();
        return AppConfig.preRelease && !string.IsNullOrWhiteSpace(AppConfig.preReleaseTag)
            ? $"{raw} ({AppConfig.preReleaseTag})"
            : raw;
    }

    private static ParsedVersion ParseCurrentVersion()
    {
        string raw = GetRawAssemblyVersion();
        string full = AppConfig.preRelease && !string.IsNullOrWhiteSpace(AppConfig.preReleaseTag)
            ? $"{raw}-{AppConfig.preReleaseTag}"
            : raw;
        return TryParseVersion(full, AppConfig.preRelease, out var v)
            ? v
            : new ParsedVersion(0, 0, 0, AppConfig.preRelease ? 0 : 1, 0);
    }

    private static string StripVersionPrefix(string version)
        => version.StartsWith('v') || version.StartsWith('V')
            ? version[1..]
            : version;

    private static string? NormalizeSha256(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        string trimmed = digest.Trim();
        if (trimmed.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed["sha256:".Length..];
        return trimmed.Length == 64 ? trimmed.ToLowerInvariant() : null;
    }

    /// <summary>
    /// Parses tags such as "v2.3", "v2.3.1", "v2.3-beta.1", "v2.3-BETA-2", "2.3 (BETA-1)".
    /// Ordering: (Major, Minor, Patch, IsStable [0=pre, 1=stable], BetaNumber).
    /// </summary>
    internal static bool TryParseVersion(string raw, bool isPreFlag, out ParsedVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string s = StripVersionPrefix(raw.Trim());
        var numMatch = VersionPrefixRegex().Match(s);
        if (!numMatch.Success) return false;

        int major = int.Parse(numMatch.Groups[1].Value);
        int minor = numMatch.Groups[2].Success ? int.Parse(numMatch.Groups[2].Value) : 0;
        int patch = numMatch.Groups[3].Success ? int.Parse(numMatch.Groups[3].Value) : 0;

        string tail = s[numMatch.Length..];
        bool hasPreTag = !string.IsNullOrWhiteSpace(tail) &&
                         (tail.Contains("beta", StringComparison.OrdinalIgnoreCase) ||
                          tail.Contains("alpha", StringComparison.OrdinalIgnoreCase) ||
                          tail.Contains("rc", StringComparison.OrdinalIgnoreCase));

        bool isPre = isPreFlag || hasPreTag;
        int betaNum = 0;
        if (isPre && !string.IsNullOrWhiteSpace(tail))
        {
            var betaMatch = FirstIntRegex().Match(tail);
            if (betaMatch.Success && int.TryParse(betaMatch.Value, out int n))
                betaNum = n;
        }

        version = new ParsedVersion(major, minor, patch, isPre ? 0 : 1, betaNum);
        return true;
    }

    internal static string CleanReleaseNotes(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return "";

        // Strip HTML tags (banner <img>, <br>, etc.) and markdown images ![...](...)
        string text = HtmlTagRegex().Replace(rawBody, "");
        text = MarkdownImageRegex().Replace(text, "");

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>();
        bool skippingDownloadBlock = false;

        foreach (var rawLine in lines)
        {
            string line = rawLine.TrimEnd();
            string trimmed = line.Trim();

            if (trimmed.StartsWith("## ") || trimmed.StartsWith("### "))
            {
                if (trimmed.Contains("Download", StringComparison.OrdinalIgnoreCase))
                {
                    skippingDownloadBlock = true;
                    continue;
                }
                skippingDownloadBlock = false;
            }

            if (skippingDownloadBlock) continue;
            if (trimmed.StartsWith('|') || trimmed.StartsWith('>')) continue;

            // Convert markdown links [Label](url) -> Label and strip bold/italic/code markers
            string clean = MarkdownLinkRegex().Replace(line, "$1");
            clean = clean.Replace("**", "").Replace("`", "");
            clean = clean.TrimEnd();

            if (clean.StartsWith("### ")) clean = clean[4..].Trim().ToUpperInvariant();
            else if (clean.StartsWith("## ")) clean = clean[3..].Trim();

            if (string.IsNullOrWhiteSpace(clean))
            {
                if (kept.Count > 0 && !string.IsNullOrEmpty(kept[^1]))
                    kept.Add("");
                continue;
            }

            kept.Add(clean);
        }

        while (kept.Count > 0 && string.IsNullOrEmpty(kept[^1]))
            kept.RemoveAt(kept.Count - 1);

        string joined = string.Join(Environment.NewLine, kept).Trim();
        const int MaxChars = 2000;
        if (joined.Length <= MaxChars) return joined;

        int cut = joined.LastIndexOf('\n', MaxChars);
        if (cut < MaxChars / 2) cut = MaxChars;
        return joined[..cut].TrimEnd() + Environment.NewLine + "...";
    }

    internal readonly record struct ParsedVersion(int Major, int Minor, int Patch, int Stability, int BetaNumber)
        : IComparable<ParsedVersion>
    {
        public int CompareTo(ParsedVersion other)
        {
            int c = Major.CompareTo(other.Major);
            if (c != 0) return c;
            c = Minor.CompareTo(other.Minor);
            if (c != 0) return c;
            c = Patch.CompareTo(other.Patch);
            if (c != 0) return c;
            c = Stability.CompareTo(other.Stability);
            if (c != 0) return c;
            return BetaNumber.CompareTo(other.BetaNumber);
        }
    }

    [GeneratedRegex(@"^(\d+)(?:\.(\d+))?(?:\.(\d+))?")]
    private static partial Regex VersionPrefixRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex FirstIntRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"!\[[^\]]*\]\([^\)]*\)")]
    private static partial Regex MarkdownImageRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\([^\)]+\)")]
    private static partial Regex MarkdownLinkRegex();
}

/// <summary>
/// Immutable result of an update check.
/// </summary>
public record UpdateResult(
    bool IsUpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? ReleaseUrl,
    string? ErrorMessage,
    string? DownloadZipUrl = null,
    string? ReleaseNotes = null,
    string? DownloadSha256 = null);
