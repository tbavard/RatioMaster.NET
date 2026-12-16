using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RatioMaster.Core.Updates;

/// <summary>Reads the releases of a GitHub repository through the public REST API.</summary>
public sealed partial class GitHubReleaseClient
{
    private readonly HttpClient _http;
    private readonly Uri _releasesUrl;

    public GitHubReleaseClient(HttpClient http, string owner, string repository, Uri? apiBase = null)
    {
        _http = http;
        var baseUri = apiBase ?? new Uri("https://api.github.com/");
        if (!baseUri.AbsoluteUri.EndsWith('/'))
        {
            baseUri = new Uri(baseUri.AbsoluteUri + "/");
        }

        _releasesUrl = new Uri(baseUri, $"repos/{owner}/{repository}/releases?per_page=30");
    }

    /// <summary>
    /// Returns the highest version that has a Windows x64 archive, ignoring drafts and,
    /// unless requested, pre-releases. Returns null when there is no such release.
    /// </summary>
    public async Task<ReleaseInfo?> GetLatestAsync(bool includePreReleases, CancellationToken cancellationToken)
    {
        using var document = await GetReleasesAsync(cancellationToken).ConfigureAwait(false);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new UpdateException("GitHub returned an unexpected answer.");
        }

        ReleaseInfo? best = null;
        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (TryRead(element, includePreReleases) is { } release && (best is null || release.Version > best.Version))
            {
                best = release;
            }
        }

        return best;
    }

    [GeneratedRegex(@"^RatioMaster-.+-win-x64\.zip$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AssetNamePattern();

    private static ReleaseInfo? TryRead(JsonElement release, bool includePreReleases)
    {
        if (Bool(release, "draft") || (Bool(release, "prerelease") && !includePreReleases))
        {
            return null;
        }

        var tag = Text(release, "tag_name");
        if (!SemanticVersion.TryParse(tag, out var version)
            || !Uri.TryCreate(Text(release, "html_url"), UriKind.Absolute, out var pageUrl)
            || !release.TryGetProperty("assets", out var assets)
            || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            var name = Text(asset, "name");
            if (name is null
                || !AssetNamePattern().IsMatch(name)
                || !Uri.TryCreate(Text(asset, "browser_download_url"), UriKind.Absolute, out var url))
            {
                continue;
            }

            var size = asset.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var bytes) ? bytes : 0;
            return new ReleaseInfo(
                version,
                tag!,
                Bool(release, "prerelease"),
                Text(release, "name") is { Length: > 0 } title ? title : tag!,
                Text(release, "body") ?? string.Empty,
                pageUrl,
                new ReleaseAsset(name, url, size, ParseDigest(Text(asset, "digest"))));
        }

        return null;
    }

    private static string? ParseDigest(string? digest)
    {
        const string prefix = "sha256:";
        if (digest is null || !digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var hex = digest[prefix.Length..].ToLowerInvariant();
        return hex.Length == 64 && hex.All(char.IsAsciiHexDigit) ? hex : null;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private async Task<JsonDocument> GetReleasesAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _releasesUrl);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("RatioMaster-Updater", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return JsonDocument.Parse("[]");
            }

            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                throw new UpdateException("GitHub is limiting requests right now. Try again later.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateException(string.Create(CultureInfo.InvariantCulture, $"GitHub answered {(int)response.StatusCode}."));
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new UpdateException("Could not reach GitHub: " + ex.Message, ex);
        }
        catch (JsonException ex)
        {
            throw new UpdateException("GitHub returned data that could not be read.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException("GitHub did not answer in time.", ex);
        }
    }
}
