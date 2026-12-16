using RatioMaster.Core.Bencode;
using RatioMaster.Core.Clients;

namespace RatioMaster.Core.Tracker;

/// <summary>Sends each request over the transport its URL asks for: HTTP(S) or UDP.</summary>
public sealed class TrackerClient(ITrackerClient http, ITrackerClient udp) : ITrackerClient, IDisposable
{
    public Task<BDictionary> RequestAsync(Uri url, ClientProfile profile, CancellationToken cancellationToken) =>
        (url.Scheme == "udp" ? udp : http).RequestAsync(url, profile, cancellationToken);

    public void Dispose() => (http as IDisposable)?.Dispose();
}
