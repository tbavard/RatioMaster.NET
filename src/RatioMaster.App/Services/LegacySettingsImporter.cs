using System.Globalization;
using System.Text.Json;
using RatioMaster.Core.Tracker;
using RatioMaster.Models;

namespace RatioMaster.Services;

/// <summary>Reads the settings.json written by the Windows Forms version.</summary>
public static class LegacySettingsImporter
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RatioMaster.NET",
        "settings.json");

    /// <summary>Returns the converted settings, or null when the file is missing, unreadable or was never saved by the user.</summary>
    public static AppSettings? TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return Convert(document.RootElement);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static AppSettings? Convert(JsonElement root)
    {
        if (Text(root, "Version", "none") == "none")
        {
            return null;
        }

        var defaults = new AppSettings();
        var client = Text(root, "Client", string.Empty);
        var version = Text(root, "ClientVersion", string.Empty);

        return new AppSettings
        {
            MinimizeToTray = Flag(root, "MinimizeToTray", false),
            CloseToTray = Flag(root, "CloseToTray", false),
            ClientName = client.Length == 0 ? defaults.ClientName : $"{client} {version}".Trim(),
            UploadRateKiB = Number(root, "UploadRate", defaults.UploadRateKiB),
            DownloadRateKiB = Number(root, "DownloadRate", defaults.DownloadRateKiB),
            IntervalSeconds = Math.Clamp(Number(root, "Interval", defaults.IntervalSeconds), 60, 3600),
            UploadJitterEnabled = Flag(root, "RandomUpload", true),
            UploadJitterMinKiB = Number(root, "MinRandUp", defaults.UploadJitterMinKiB),
            UploadJitterMaxKiB = Number(root, "MaxRandUp", defaults.UploadJitterMaxKiB),
            DownloadJitterEnabled = Flag(root, "RandomDownload", true),
            DownloadJitterMinKiB = Number(root, "MinRandDown", defaults.DownloadJitterMinKiB),
            DownloadJitterMaxKiB = Number(root, "MaxRandDown", defaults.DownloadJitterMaxKiB),
            AnnounceUploadRandomEnabled = Flag(root, "RandomUploadNext", false),
            AnnounceUploadMinKiB = Number(root, "MinRandUpNext", defaults.AnnounceUploadMinKiB),
            AnnounceUploadMaxKiB = Number(root, "MaxRandUpNext", defaults.AnnounceUploadMaxKiB),
            AnnounceDownloadRandomEnabled = Flag(root, "RandomDownloadNext", false),
            AnnounceDownloadMinKiB = Number(root, "MinRandDownNext", defaults.AnnounceDownloadMinKiB),
            AnnounceDownloadMaxKiB = Number(root, "MaxRandDownNext", defaults.AnnounceDownloadMaxKiB),
            RequestScrape = Flag(root, "ScrapeInfo", true),
            IgnoreTrackerFailure = Flag(root, "IgnoreFailureReason", false),
            ListenForPeers = Flag(root, "TCPListener", false),
            ProxyType = ParseProxyType(Text(root, "ProxyType", "None")),
            ProxyHost = Text(root, "ProxyHost", string.Empty),
            ProxyPort = Number(root, "ProxyPort", 0),
            ProxyUser = Text(root, "ProxyUser", string.Empty),
            ProxyPassword = Text(root, "ProxyPass", string.Empty),
        };
    }

    private static ProxyType ParseProxyType(string value) => value.ToUpperInvariant() switch
    {
        "HTTP" => ProxyType.Http,
        "SOCKS4" => ProxyType.Socks4,
        "SOCKS4A" => ProxyType.Socks4a,
        "SOCKS5" => ProxyType.Socks5,
        _ => ProxyType.None,
    };

    private static string Text(JsonElement root, string name, string fallback) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    private static bool Flag(JsonElement root, string name, bool fallback) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : fallback;

    private static int Number(JsonElement root, string name, int fallback) =>
        int.TryParse(Text(root, name, string.Empty), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : fallback;
}
