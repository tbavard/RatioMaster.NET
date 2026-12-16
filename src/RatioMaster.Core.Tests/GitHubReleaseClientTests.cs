using System.Net;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Updates;
using static RatioMaster.Core.Tests.Support.ReleaseJson;

namespace RatioMaster.Core.Tests;

public class GitHubReleaseClientTests
{
    private static (GitHubReleaseClient Client, StubHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond, Uri? apiBase = null)
    {
        var handler = new StubHandler(respond);
        return (new GitHubReleaseClient(new HttpClient(handler), "tbavard", "RatioMaster.NET", apiBase), handler);
    }

    private static (GitHubReleaseClient Client, StubHandler Handler) WithReleases(params string[] releases) =>
        Create(_ => StubHandler.Json(List(releases)));

    [Fact]
    public async Task Picks_the_highest_stable_release_and_ignores_drafts_and_pre_releases()
    {
        var (client, _) = WithReleases(
            Release("v2.1.0", draft: true),
            Release("v2.0.1"),
            Release("v2.2.0-beta.1", prerelease: true),
            Release("v2.0.0"));

        var latest = await client.GetLatestAsync(includePreReleases: false, CancellationToken.None);

        Assert.Equal("2.0.1", latest!.Version.ToString());
        Assert.False(latest.IsPreRelease);
    }

    [Fact]
    public async Task Can_include_pre_releases()
    {
        var (client, _) = WithReleases(Release("v2.0.0"), Release("v2.1.0-beta.2", prerelease: true));

        var latest = await client.GetLatestAsync(includePreReleases: true, CancellationToken.None);

        Assert.Equal("2.1.0-beta.2", latest!.Version.ToString());
        Assert.True(latest.IsPreRelease);
    }

    [Fact]
    public async Task Does_not_rely_on_the_order_of_the_list()
    {
        var (client, _) = WithReleases(Release("v1.0.0"), Release("v2.0.0"), Release("v1.5.0"));

        Assert.Equal("2.0.0", (await client.GetLatestAsync(false, CancellationToken.None))!.Version.ToString());
    }

    [Fact]
    public async Task Reads_the_details_of_the_release_and_its_archive()
    {
        var digest = "sha256:" + new string('A', 64);
        var (client, _) = WithReleases(Release("v2.0.0", body: "Line 1", name: "RatioMaster 2.0.0", assets: Asset("2.0.0", 93_000_000, digest)));

        var latest = (await client.GetLatestAsync(false, CancellationToken.None))!;

        Assert.Equal("v2.0.0", latest.Tag);
        Assert.Equal("RatioMaster 2.0.0", latest.Name);
        Assert.Equal("Line 1", latest.Notes);
        Assert.Equal("https://github.com/tbavard/RatioMaster.NET/releases/tag/v2.0.0", latest.PageUrl.AbsoluteUri);
        Assert.Equal("RatioMaster-2.0.0-win-x64.zip", latest.Asset.Name);
        Assert.Equal(93_000_000, latest.Asset.Size);
        Assert.Equal(new string('a', 64), latest.Asset.Sha256);
        Assert.StartsWith("https://github.com/tbavard/RatioMaster.NET/releases/download/v2.0.0/", latest.Asset.DownloadUrl.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("sha1:abcdef")]
    [InlineData("sha256:not-hex")]
    [InlineData("sha256:abcd")]
    public async Task Ignores_missing_or_malformed_digests(string? digest)
    {
        var (client, _) = WithReleases(Release("v2.0.0", assets: Asset("2.0.0", digest: digest)));

        Assert.Null((await client.GetLatestAsync(false, CancellationToken.None))!.Asset.Sha256);
    }

    [Fact]
    public async Task Picks_the_windows_x64_archive_among_several_files()
    {
        var assets = string.Join(",", Asset("2.0.0", name: "RatioMaster-2.0.0-win-arm64.zip"), Asset("2.0.0", name: "notes.txt"), Asset("2.0.0"));
        var (client, _) = WithReleases(Release("v2.0.0", assets: assets));

        Assert.Equal("RatioMaster-2.0.0-win-x64.zip", (await client.GetLatestAsync(false, CancellationToken.None))!.Asset.Name);
    }

    [Fact]
    public async Task Skips_releases_without_an_archive_or_with_an_unusable_tag()
    {
        var (client, _) = WithReleases(
            Release("v3.0.0", assets: Asset("3.0.0", name: "source.tar.gz")),
            Release("nightly"),
            Release("v1.0.0"));

        Assert.Equal("1.0.0", (await client.GetLatestAsync(false, CancellationToken.None))!.Version.ToString());
    }

    [Fact]
    public async Task Returns_null_when_there_is_nothing_to_offer()
    {
        var (client, _) = WithReleases();

        Assert.Null(await client.GetLatestAsync(true, CancellationToken.None));
    }

    [Fact]
    public async Task A_missing_repository_or_no_releases_is_not_an_error()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await client.GetLatestAsync(true, CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Reports_rate_limiting(HttpStatusCode status)
    {
        var (client, _) = Create(_ => new HttpResponseMessage(status));

        var error = await Assert.ThrowsAsync<UpdateException>(() => client.GetLatestAsync(false, CancellationToken.None));

        Assert.Contains("limiting", error.Message);
    }

    [Fact]
    public async Task Reports_server_errors()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<UpdateException>(() => client.GetLatestAsync(false, CancellationToken.None));

        Assert.Contains("500", error.Message);
    }

    [Fact]
    public async Task Reports_network_failures()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("no network"));

        var error = await Assert.ThrowsAsync<UpdateException>(() => client.GetLatestAsync(false, CancellationToken.None));

        Assert.Contains("no network", error.Message);
    }

    [Theory]
    [InlineData("<html>oops</html>")]
    [InlineData("{\"message\":\"object instead of a list\"}")]
    public async Task Reports_answers_that_are_not_a_release_list(string body)
    {
        var (client, _) = Create(_ => StubHandler.Json(body));

        await Assert.ThrowsAsync<UpdateException>(() => client.GetLatestAsync(false, CancellationToken.None));
    }

    [Fact]
    public async Task Identifies_itself_as_github_requires()
    {
        var (client, handler) = WithReleases();

        await client.GetLatestAsync(false, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("api.github.com", request.RequestUri!.Host);
        Assert.Equal("/repos/tbavard/RatioMaster.NET/releases", request.RequestUri.AbsolutePath);
        Assert.Contains("RatioMaster-Updater", request.Headers.UserAgent.ToString());
        Assert.Contains("application/vnd.github+json", request.Headers.Accept.ToString());
    }

    [Theory]
    [InlineData("http://127.0.0.1:8099")]
    [InlineData("http://127.0.0.1:8099/")]
    public async Task The_api_address_can_be_replaced(string apiBase)
    {
        var (client, handler) = Create(_ => StubHandler.Json(List()), new Uri(apiBase));

        await client.GetLatestAsync(false, CancellationToken.None);

        Assert.Equal("http://127.0.0.1:8099/repos/tbavard/RatioMaster.NET/releases?per_page=30", Assert.Single(handler.Requests).RequestUri!.AbsoluteUri);
    }
}

public class UpdateCheckerTests
{
    private static UpdateChecker Create(params string[] releases) =>
        new(new GitHubReleaseClient(new HttpClient(new StubHandler(_ => StubHandler.Json(ReleaseJson.List(releases)))), "o", "r"));

    private static SemanticVersion V(string text) => SemanticVersion.Parse(text);

    [Fact]
    public async Task Offers_a_newer_release()
    {
        var update = await Create(ReleaseJson.Release("v2.1.0")).CheckAsync(V("2.0.0"), false, CancellationToken.None);

        Assert.Equal("2.1.0", update!.Version.ToString());
    }

    [Theory]
    [InlineData("2.1.0")]
    [InlineData("3.0.0")]
    public async Task Offers_nothing_when_up_to_date_or_ahead(string installed)
    {
        Assert.Null(await Create(ReleaseJson.Release("v2.1.0")).CheckAsync(V(installed), false, CancellationToken.None));
    }

    [Fact]
    public async Task Hides_pre_releases_from_users_on_a_stable_version()
    {
        var checker = Create(ReleaseJson.Release("v2.1.0-beta.1", prerelease: true));

        Assert.Null(await checker.CheckAsync(V("2.0.0"), false, CancellationToken.None));
        Assert.NotNull(await checker.CheckAsync(V("2.0.0"), true, CancellationToken.None));
    }

    [Fact]
    public async Task Users_on_a_pre_release_always_see_newer_pre_releases()
    {
        var checker = Create(ReleaseJson.Release("v2.0.0-beta.2", prerelease: true));

        Assert.NotNull(await checker.CheckAsync(V("2.0.0-beta.1"), false, CancellationToken.None));
    }

    [Fact]
    public async Task The_final_release_is_offered_to_users_on_its_beta()
    {
        var update = await Create(ReleaseJson.Release("v2.0.0")).CheckAsync(V("2.0.0-beta.1"), false, CancellationToken.None);

        Assert.Equal("2.0.0", update!.Version.ToString());
    }
}
