using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using RatioMaster.Core.Tracker;
using RatioMaster.Models;
using RatioMaster.Services;

namespace RatioMaster.App.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private string SettingsPath => _dir.File("settings.json");

    private string LegacyPath => _dir.File("legacy.json");

    private SettingsService Create() =>
        new(NullLogger<SettingsService>.Instance, SettingsPath, LegacyPath);

    private const string LegacySample = """
        {"Version":"1.0","Client":"BitComet","ClientVersion":"1.20","UploadRate":"120","DownloadRate":"40",
         "Interval":"900","RandomUpload":true,"MinRandUp":"2","MaxRandUp":"20","RandomUploadNext":true,
         "MinRandUpNext":"30","MaxRandUpNext":"90","ScrapeInfo":false,"IgnoreFailureReason":true,"TCPListener":true,
         "ProxyType":"SOCKS5","ProxyHost":"proxy.example","ProxyPort":"1080","ProxyUser":"bob","ProxyPass":"secret123",
         "MinimizeToTray":false,"CloseToTray":true}
        """;

    [Fact]
    public void Defaults_are_used_when_nothing_exists()
    {
        var settings = Create().Current;

        Assert.Equal("qBittorrent 5.2.4", settings.ClientName);
        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void Legacy_settings_are_imported_and_written_to_the_new_file()
    {
        File.WriteAllText(LegacyPath, LegacySample);

        var settings = Create().Current;

        Assert.Equal("BitComet 1.20", settings.ClientName);
        Assert.Equal(120, settings.UploadRateKiB);
        Assert.Equal(40, settings.DownloadRateKiB);
        Assert.Equal(900, settings.IntervalSeconds);
        Assert.True(settings.UploadJitterEnabled);
        Assert.Equal(2, settings.UploadJitterMinKiB);
        Assert.Equal(20, settings.UploadJitterMaxKiB);
        Assert.True(settings.AnnounceUploadRandomEnabled);
        Assert.Equal(30, settings.AnnounceUploadMinKiB);
        Assert.False(settings.RequestScrape);
        Assert.True(settings.IgnoreTrackerFailure);
        Assert.True(settings.ListenForPeers);
        Assert.Equal(ProxyType.Socks5, settings.ProxyType);
        Assert.Equal("proxy.example", settings.ProxyHost);
        Assert.Equal(1080, settings.ProxyPort);
        Assert.Equal("secret123", settings.ProxyPassword);
        Assert.False(settings.MinimizeToTray);
        Assert.True(settings.CloseToTray);
        Assert.True(File.Exists(SettingsPath));
    }

    [Fact]
    public void An_existing_file_wins_over_the_legacy_one()
    {
        File.WriteAllText(LegacyPath, LegacySample);
        File.WriteAllText(SettingsPath, """{"ClientName":"Deluge 1.3.6","UploadRateKiB":7}""");

        var settings = Create().Current;

        Assert.Equal("Deluge 1.3.6", settings.ClientName);
        Assert.Equal(7, settings.UploadRateKiB);
    }

    [Fact]
    public void The_proxy_password_is_never_written_in_clear_text_and_comes_back()
    {
        var service = Create();
        service.Current.ProxyPassword = "p@ss w0rd é";
        service.Save();

        var raw = File.ReadAllText(SettingsPath);
        Assert.DoesNotContain("p@ss", raw);
        Assert.Contains("\"dpapi:", raw);
        Assert.Equal("p@ss w0rd é", Create().Current.ProxyPassword);
    }

    [Fact]
    public void An_empty_password_stays_empty()
    {
        var service = Create();
        service.Save();

        Assert.Contains("\"ProxyPassword\": \"\"", File.ReadAllText(SettingsPath));
        Assert.Equal(string.Empty, Create().Current.ProxyPassword);
    }

    [Fact]
    public void A_plain_text_password_from_an_older_file_is_still_read()
    {
        File.WriteAllText(SettingsPath, """{"ProxyPassword":"old-plain"}""");

        Assert.Equal("old-plain", Create().Current.ProxyPassword);
    }

    [Fact]
    public void A_password_that_cannot_be_decrypted_becomes_empty()
    {
        File.WriteAllText(SettingsPath, """{"ClientName":"Deluge 1.3.6","ProxyPassword":"dpapi:AAAA"}""");

        var settings = Create().Current;

        Assert.Equal(string.Empty, settings.ProxyPassword);
        Assert.Equal("Deluge 1.3.6", settings.ClientName);
    }

    [Fact]
    public void A_corrupt_file_falls_back_to_defaults()
    {
        File.WriteAllText(SettingsPath, "{ not json");

        Assert.Equal("qBittorrent 5.2.4", Create().Current.ClientName);
    }

    [Fact]
    public void Save_notifies_subscribers_and_persists_changes()
    {
        var service = Create();
        var notified = 0;
        service.Changed += () => notified++;

        service.Current.UploadRateKiB = 555;
        service.Save();

        Assert.Equal(1, notified);
        Assert.Equal(555, Create().Current.UploadRateKiB);
    }

    [Fact]
    public void Enums_are_stored_as_text()
    {
        var service = Create();
        service.Current.Theme = AppTheme.Dark;
        service.Current.ProxyType = ProxyType.Http;
        service.Save();

        using var document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        Assert.Equal("Dark", document.RootElement.GetProperty("Theme").GetString());
        Assert.Equal("Http", document.RootElement.GetProperty("ProxyType").GetString());
    }

    [Fact]
    public void Settings_that_were_never_saved_by_the_old_version_are_not_imported()
    {
        File.WriteAllText(LegacyPath, """{"Version":"none","Client":"BitComet"}""");

        Assert.Equal("qBittorrent 5.2.4", Create().Current.ClientName);
        Assert.False(File.Exists(SettingsPath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[1,2]")]
    [InlineData("{ broken")]
    public void Unusable_legacy_files_are_ignored(string content)
    {
        File.WriteAllText(LegacyPath, content);

        Assert.Null(LegacySettingsImporter.TryLoad(LegacyPath));
    }

    [Fact]
    public void A_missing_legacy_file_is_ignored()
    {
        Assert.Null(LegacySettingsImporter.TryLoad(_dir.File("nope.json")));
    }

    [Theory]
    [InlineData("None", ProxyType.None)]
    [InlineData("HTTP", ProxyType.Http)]
    [InlineData("SOCKS4", ProxyType.Socks4)]
    [InlineData("SOCKS4a", ProxyType.Socks4a)]
    [InlineData("SOCKS5", ProxyType.Socks5)]
    [InlineData("something else", ProxyType.None)]
    public void Legacy_proxy_names_are_mapped(string legacy, ProxyType expected)
    {
        File.WriteAllText(LegacyPath, $$"""{"Version":"1.0","ProxyType":"{{legacy}}"}""");

        Assert.Equal(expected, LegacySettingsImporter.TryLoad(LegacyPath)!.ProxyType);
    }

    [Fact]
    public void Legacy_missing_values_use_the_current_defaults_and_the_interval_is_bounded()
    {
        File.WriteAllText(LegacyPath, """{"Version":"1.0","Interval":"99999"}""");

        var settings = LegacySettingsImporter.TryLoad(LegacyPath)!;

        Assert.Equal(3600, settings.IntervalSeconds);
        Assert.False(settings.MinimizeToTray);
        Assert.False(settings.CloseToTray);
        Assert.Equal("qBittorrent 5.2.4", settings.ClientName);
    }
}
