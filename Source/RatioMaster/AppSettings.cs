namespace RatioMaster_source
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    public class AppSettings
    {
        // App
        public string Version { get; set; } = "none";
        public bool BalloonTip { get; set; }
        public bool MinimizeToTray { get; set; } = true;
        public bool CloseToTray { get; set; } = true;
        public bool Enable24HFormat { get; set; }

        // Client
        public string Client { get; set; } = "uTorrent";
        public string ClientVersion { get; set; } = "3.3.2";
        public bool NewValues { get; set; } = true;

        // Speeds
        public string UploadRate { get; set; } = "60";
        public string DownloadRate { get; set; } = "25";
        public string Interval { get; set; } = "1800";
        public string FileSize { get; set; } = "0";
        public string Directory { get; set; } = "";

        // Toggles
        public bool TCPListener { get; set; } = true;
        public bool ScrapeInfo { get; set; } = true;
        public bool EnableLog { get; set; } = true;

        // Random values
        public bool RandomUpload { get; set; } = true;
        public bool RandomDownload { get; set; } = true;
        public string MinRandUp { get; set; } = "1";
        public string MaxRandUp { get; set; } = "10";
        public string MinRandDown { get; set; } = "1";
        public string MaxRandDown { get; set; } = "10";

        // Custom values
        public string CustomKey { get; set; } = "";
        public string CustomPeerID { get; set; } = "";
        public string CustomPeers { get; set; } = "";
        public string CustomPort { get; set; } = "";

        // Stop after
        public string StopWhen { get; set; } = "Never";
        public string StopAfter { get; set; } = "0";

        // Proxy
        public string ProxyType { get; set; } = "None";
        public string ProxyHost { get; set; } = "";
        public string ProxyUser { get; set; } = "";
        public string ProxyPass { get; set; } = "";
        public string ProxyPort { get; set; } = "";

        // Random on next update
        public bool RandomUploadNext { get; set; }
        public bool RandomDownloadNext { get; set; }
        public string MinRandUpNext { get; set; } = "50";
        public string MaxRandUpNext { get; set; } = "100";
        public string MinRandDownNext { get; set; } = "10";
        public string MaxRandDownNext { get; set; } = "50";

        // Other
        public bool IgnoreFailureReason { get; set; }
    }

    public static class SettingsManager
    {
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RatioMaster.NET",
            "settings.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
        };

        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                    return new AppSettings();

                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                var dir = Path.GetDirectoryName(SettingsPath)!;
                if (!System.IO.Directory.Exists(dir))
                    System.IO.Directory.CreateDirectory(dir);

                var json = JsonSerializer.Serialize(settings, JsonOptions);
                File.WriteAllText(SettingsPath, json);
            }
            catch
            {
                // Silently fail - settings are non-critical
            }
        }
    }
}
