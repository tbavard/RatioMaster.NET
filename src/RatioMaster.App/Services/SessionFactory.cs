using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Torrents;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Services;

/// <summary>A running session together with the transport it owns.</summary>
public sealed class SessionHandle(RatioSession session, TrackerClient tracker) : IAsyncDisposable
{
    public RatioSession Session { get; } = session;

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        tracker.Dispose();
    }
}

public interface ISessionFactory
{
    SessionHandle Create(TorrentMetadata torrent, TorrentEntry options);
}

public sealed class SessionFactory(
    ISettingsService settings,
    ClientCatalog catalog,
    ILoggerFactory loggerFactory) : ISessionFactory
{
    private static readonly Lazy<string> LocalIp = new(DetectLocalIp);

    public SessionHandle Create(TorrentMetadata torrent, TorrentEntry options)
    {
        var s = settings.Current;
        var profile = catalog.GetOrDefault(options.ClientName);

        var proxy = new ProxySettings(s.ProxyType, s.ProxyHost, s.ProxyPort, s.ProxyUser, s.ProxyPassword);
        var tracker = new TrackerClient(
            new HttpTrackerClient(proxy, s.AcceptInvalidCertificates),
            proxy.IsEnabled ? new NoUdpThroughProxy() : new UdpTrackerClient());

        var sessionSettings = new SessionSettings
        {
            Port = options.CustomPort,
            NumWant = options.CustomNumWant,
            UploadRate = options.UploadRateKiB * 1024L,
            DownloadRate = options.DownloadRateKiB * 1024L,
            InitialPercentComplete = options.InitialPercent,
            Interval = s.IntervalSeconds,
            UploadJitter = s.UploadJitterEnabled ? new RateJitter(s.UploadJitterMinKiB, s.UploadJitterMaxKiB) : null,
            DownloadJitter = s.DownloadJitterEnabled ? new RateJitter(s.DownloadJitterMinKiB, s.DownloadJitterMaxKiB) : null,
            RandomizeUploadOnAnnounce = s.AnnounceUploadRandomEnabled ? new RateJitter(s.AnnounceUploadMinKiB, s.AnnounceUploadMaxKiB) : null,
            RandomizeDownloadOnAnnounce = s.AnnounceDownloadRandomEnabled ? new RateJitter(s.AnnounceDownloadMinKiB, s.AnnounceDownloadMaxKiB) : null,
            ListenForPeers = s.ListenForPeers && !proxy.IsEnabled,
            RequestScrape = s.RequestScrape,
            PauseUploadWithoutLeechers = s.PauseUploadWithoutLeechers,
            IgnoreTrackerFailure = s.IgnoreTrackerFailure,
            StopCondition = new StopCondition((StopKind)Math.Clamp(options.StopKindIndex, 0, 6), options.StopValue),
            LocalIp = LocalIp.Value,
        };

        var session = new RatioSession(
            torrent,
            profile,
            BuildIdentity(profile, options),
            sessionSettings,
            tracker,
            logger: loggerFactory.CreateLogger(LogEntry.TorrentCategoryPrefix + torrent.Name));

        return new SessionHandle(session, tracker);
    }

    private static ClientIdentity BuildIdentity(ClientProfile profile, TorrentEntry options)
    {
        var generated = ClientIdentity.Generate(profile);
        return new ClientIdentity(
            string.IsNullOrWhiteSpace(options.CustomPeerId) ? generated.PeerId : options.CustomPeerId.Trim(),
            string.IsNullOrWhiteSpace(options.CustomKey) ? generated.Key : options.CustomKey.Trim());
    }

    private static string DetectLocalIp()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(IPAddress.Parse("192.0.2.1"), 9);
            return ((IPEndPoint)socket.LocalEndPoint!).Address.ToString();
        }
        catch (SocketException)
        {
            return "127.0.0.1";
        }
    }
}

/// <summary>UDP cannot go through an HTTP or SOCKS proxy; refusing it keeps the real address of the user hidden.</summary>
internal sealed class NoUdpThroughProxy : ITrackerClient
{
    public Task<RatioMaster.Core.Bencode.BDictionary> RequestAsync(Uri url, RatioMaster.Core.Clients.ClientProfile profile, CancellationToken cancellationToken) =>
        Task.FromException<RatioMaster.Core.Bencode.BDictionary>(new TrackerException("UDP trackers are not used while a proxy is configured."));
}
