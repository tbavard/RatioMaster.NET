using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using RatioMaster.Core.Updates;
using RatioMaster.Models;
using RatioMaster.Services;

namespace RatioMaster.App.Tests;

internal sealed class FakeSettings : ISettingsService
{
    public AppSettings Current { get; } = new();

    public int SaveCount { get; private set; }

    public event Action? Changed;

    public void Save()
    {
        SaveCount++;
        Changed?.Invoke();
    }
}

internal sealed class RespondingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}

public sealed class UpdateServiceTests : IDisposable
{
    private const string AssetUrl = "https://github.com/tbavard/RatioMaster.NET/releases/download/v{0}/RatioMaster-{0}-win-x64.zip";

    private readonly TempDirectory _dir = new();
    private readonly FakeSettings _settings = new();

    public void Dispose() => _dir.Dispose();

    private static string ReleaseJson(string version, bool prerelease = false, long size = 100, string? digest = null)
    {
        var digestPart = digest is null ? string.Empty : $",\"digest\":\"sha256:{digest}\"";
        return $$"""
            {"tag_name":"v{{version}}","name":"RatioMaster {{version}}","draft":false,"prerelease":{{prerelease.ToString().ToLowerInvariant()}},
             "body":"notes","html_url":"https://github.com/tbavard/RatioMaster.NET/releases/tag/v{{version}}",
             "assets":[{"name":"RatioMaster-{{version}}-win-x64.zip","size":{{size}},"browser_download_url":"{{string.Format(AssetUrl, version)}}"{{digestPart}}}]}
            """;
    }

    private static HttpResponseMessage Json(params string[] releases) =>
        new(HttpStatusCode.OK) { Content = new StringContent("[" + string.Join(",", releases) + "]", Encoding.UTF8, "application/json") };

    private string InstallFolder()
    {
        var folder = _dir.File("install/RatioMaster");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "RatioMaster.exe"), "exe");
        File.WriteAllText(Path.Combine(folder, "RatioMaster.dll"), "dll");
        return folder;
    }

    private UpdateService Create(string installed, Func<HttpRequestMessage, HttpResponseMessage> respond, string? installDirectory = null) =>
        new(
            _settings,
            new HttpClient(new RespondingHandler(respond)),
            new UpdateOptions("tbavard", "RatioMaster.NET", SemanticVersion.Parse(installed), installDirectory ?? InstallFolder(), _dir.File("staging")),
            NullLogger<UpdateService>.Instance);

    [Fact]
    public async Task Reports_that_the_installed_version_is_the_latest()
    {
        var outcome = await Create("2.0.0", _ => Json(ReleaseJson("2.0.0"))).CheckAsync(userInitiated: false);

        Assert.Equal(UpdateStatus.UpToDate, outcome.Status);
        Assert.Null(outcome.Release);
        Assert.Contains("latest", outcome.Message);
    }

    [Fact]
    public async Task Offers_a_newer_version()
    {
        var outcome = await Create("2.0.0", _ => Json(ReleaseJson("2.1.0"), ReleaseJson("2.0.0"))).CheckAsync(userInitiated: false);

        Assert.Equal(UpdateStatus.Available, outcome.Status);
        Assert.Equal("2.1.0", outcome.Release!.Version.ToString());
    }

    [Fact]
    public async Task A_skipped_version_is_silent_at_startup_but_offered_on_request()
    {
        _settings.Current.SkippedUpdateVersion = "2.1.0";
        var service = Create("2.0.0", _ => Json(ReleaseJson("2.1.0")));

        Assert.Equal(UpdateStatus.Skipped, (await service.CheckAsync(userInitiated: false)).Status);
        Assert.Equal(UpdateStatus.Available, (await service.CheckAsync(userInitiated: true)).Status);
    }

    [Fact]
    public async Task A_version_newer_than_the_skipped_one_is_offered_again()
    {
        _settings.Current.SkippedUpdateVersion = "2.1.0";

        var outcome = await Create("2.0.0", _ => Json(ReleaseJson("2.2.0"))).CheckAsync(userInitiated: false);

        Assert.Equal(UpdateStatus.Available, outcome.Status);
    }

    [Fact]
    public async Task Skip_remembers_the_version_and_saves_the_settings()
    {
        var service = Create("2.0.0", _ => Json(ReleaseJson("2.1.0")));
        var release = (await service.CheckAsync(userInitiated: false)).Release!;

        service.Skip(release);

        Assert.Equal("2.1.0", _settings.Current.SkippedUpdateVersion);
        Assert.Equal(1, _settings.SaveCount);
    }

    [Fact]
    public async Task Pre_releases_are_offered_only_when_the_setting_allows_it()
    {
        var service = Create("2.0.0", _ => Json(ReleaseJson("2.1.0-beta.1", prerelease: true)));

        Assert.Equal(UpdateStatus.UpToDate, (await service.CheckAsync(false)).Status);

        _settings.Current.IncludePreReleases = true;
        Assert.Equal(UpdateStatus.Available, (await service.CheckAsync(false)).Status);
    }

    [Fact]
    public async Task A_network_failure_is_reported_not_thrown()
    {
        var outcome = await Create("2.0.0", _ => throw new HttpRequestException("offline")).CheckAsync(userInitiated: true);

        Assert.Equal(UpdateStatus.Failed, outcome.Status);
        Assert.Contains("offline", outcome.Message);
    }

    [Fact]
    public async Task Cancelling_the_check_cancels_it()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var service = Create("2.0.0", _ => Json());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckAsync(true, cts.Token));
    }

    [Fact]
    public async Task Prepares_the_new_version_in_a_folder_named_after_it_and_clears_old_attempts()
    {
        using var zipStream = new MemoryStream();
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("RatioMaster/RatioMaster.exe").Open());
            writer.Write("new exe");
        }

        var bytes = zipStream.ToArray();
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var service = Create(
            "2.0.0",
            request => request.RequestUri!.Host == "api.github.com"
                ? Json(ReleaseJson("2.1.0", size: bytes.Length, digest: digest))
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        var stale = _dir.File("staging/1.0.0/leftover.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        File.WriteAllText(stale, "old attempt");

        var release = (await service.CheckAsync(false)).Release!;
        var folder = await service.PrepareAsync(release, null);

        Assert.Equal("new exe", File.ReadAllText(Path.Combine(folder, "RatioMaster.exe")));
        Assert.StartsWith(Path.Combine(_dir.Path, "staging", "2.1.0"), folder);
        Assert.False(File.Exists(stale));
    }

    [Fact]
    public void A_regular_installation_can_update_itself()
    {
        Assert.Null(Create("2.0.0", _ => Json()).WhyCannotInstall);
    }

    [Fact]
    public void A_build_folder_cannot_update_itself()
    {
        var folder = _dir.File("repo/bin/Debug/app");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "RatioMaster.exe"), "x");
        File.WriteAllText(Path.Combine(folder, "RatioMaster.dll"), "x");

        Assert.Contains("build folder", Create("2.0.0", _ => Json(), folder).WhyCannotInstall);
    }

    [Fact]
    public void Exposes_the_installed_version()
    {
        Assert.Equal("2.0.0-beta.1", Create("2.0.0-beta.1", _ => Json()).CurrentVersion.ToString());
    }
}

public sealed class UpdateSettingsTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Updates_are_checked_by_default_and_stable_only()
    {
        var settings = new AppSettings();

        Assert.True(settings.CheckForUpdates);
        Assert.False(settings.IncludePreReleases);
        Assert.Equal(string.Empty, settings.SkippedUpdateVersion);
    }

    [Fact]
    public void The_update_preferences_survive_a_restart()
    {
        var path = _dir.File("settings.json");
        var service = new SettingsService(NullLogger<SettingsService>.Instance, path, _dir.File("legacy.json"));
        service.Current.CheckForUpdates = false;
        service.Current.IncludePreReleases = true;
        service.Current.SkippedUpdateVersion = "2.1.0";
        service.Save();

        var reloaded = new SettingsService(NullLogger<SettingsService>.Instance, path, _dir.File("legacy.json")).Current;

        Assert.False(reloaded.CheckForUpdates);
        Assert.True(reloaded.IncludePreReleases);
        Assert.Equal("2.1.0", reloaded.SkippedUpdateVersion);
    }

    [Fact]
    public void An_older_settings_file_keeps_the_new_defaults()
    {
        var path = _dir.File("settings.json");
        File.WriteAllText(path, """{"ClientName":"Deluge 1.3.6"}""");

        var settings = new SettingsService(NullLogger<SettingsService>.Instance, path, _dir.File("legacy.json")).Current;

        Assert.True(settings.CheckForUpdates);
        Assert.False(settings.IncludePreReleases);
    }
}
