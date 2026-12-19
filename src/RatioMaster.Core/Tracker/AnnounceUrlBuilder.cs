using System.Globalization;
using RatioMaster.Core.Clients;

namespace RatioMaster.Core.Tracker;

public enum AnnounceEvent
{
    None,
    Started,
    Stopped,
    Completed,
}

public sealed record AnnounceParameters(
    Uri Tracker,
    byte[] InfoHash,
    ClientIdentity Identity,
    int Port,
    long Uploaded,
    long Downloaded,
    long Left,
    long TotalSize,
    int NumWant,
    AnnounceEvent Event,
    string LocalIp,
    ReadOnlyMemory<byte>? TrackerId = null);

public static class AnnounceUrlBuilder
{
    /// <summary>Peers exchange 16 KiB blocks, so real clients count both directions in whole blocks.</summary>
    private const long BlockSize = 0x4000;

    public static Uri BuildAnnounce(ClientProfile profile, AnnounceParameters p)
    {
        var uploaded = RoundDown(p.Uploaded, BlockSize);

        // Only the last block of a torrent is shorter: once everything is there, the exact amount is reported.
        var downloaded = p.Left <= 0 ? Math.Max(0, p.Downloaded) : RoundDown(p.Downloaded, BlockSize);
        var left = Math.Clamp(p.Left, 0, p.TotalSize);
        var numWant = p.NumWant > 0 ? p.NumWant : p.Left <= 0 ? profile.SeedingNumWant ?? profile.DefNumWant : profile.DefNumWant;
        if (p.Event == AnnounceEvent.Stopped && !profile.KeepNumWantOnStop)
        {
            numWant = 0;
        }

        var template = p.Event == AnnounceEvent.Started && !profile.LocalIpOnStart
            ? profile.Query.Replace("&natmapped=1&localip={localip}", string.Empty, StringComparison.Ordinal)
            : profile.Query;
        var query = template
            .Replace("{infohash}", PercentEncoding.Encode(p.InfoHash, profile.HashUpperCase, profile.Unreserved), StringComparison.Ordinal)
            .Replace("{peerid}", p.Identity.PeerId, StringComparison.Ordinal)
            .Replace("{port}", Format(p.Port), StringComparison.Ordinal)
            .Replace("{uploaded}", Format(uploaded), StringComparison.Ordinal)
            .Replace("{downloaded}", Format(downloaded), StringComparison.Ordinal)
            .Replace("{left}", Format(left), StringComparison.Ordinal)
            .Replace("{numwant}", Format(numWant), StringComparison.Ordinal)
            .Replace("{key}", p.Identity.Key, StringComparison.Ordinal)
            .Replace("{localip}", p.LocalIp, StringComparison.Ordinal)
            .Replace("{event}", EventFragment(p.Event), StringComparison.Ordinal);

        // BEP 3: the "tracker id" a tracker gave is sent back to it with the next announces.
        if (p.TrackerId is { Length: > 0 } trackerId)
        {
            query += "&trackerid=" + PercentEncoding.Encode(trackerId.Span, profile.HashUpperCase, profile.Unreserved);
        }

        // OriginalString, not AbsoluteUri: the tracker address and the escaping must go out exactly as written.
        return new Uri(Append(p.Tracker.OriginalString, query));
    }

    public static Uri? BuildScrape(ClientProfile profile, Uri announce, byte[] infoHash)
    {
        var url = announce.OriginalString;
        var queryStart = url.IndexOf('?', StringComparison.Ordinal);
        var pathPart = queryStart < 0 ? url : url[..queryStart];
        var queryPart = queryStart < 0 ? string.Empty : url[queryStart..];

        var slash = pathPart.LastIndexOf('/');
        const string announceWord = "announce";
        if (slash < 0 || string.Compare(pathPart, slash + 1, announceWord, 0, announceWord.Length, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return null;
        }

        var scrape = pathPart[..(slash + 1)] + "scrape" + pathPart[(slash + 1 + announceWord.Length)..] + queryPart;
        return new Uri(Append(scrape, "info_hash=" + PercentEncoding.Encode(infoHash, profile.HashUpperCase, profile.Unreserved)));
    }

    /// <summary>The value substituted for "{event}": a full "&amp;event=..." fragment, or nothing.</summary>
    public static string EventFragment(AnnounceEvent announceEvent) => announceEvent switch
    {
        AnnounceEvent.Started => "&event=started",
        AnnounceEvent.Stopped => "&event=stopped",
        AnnounceEvent.Completed => "&event=completed",
        _ => string.Empty,
    };

    private static string Append(string url, string query) =>
        url + (url.Contains('?', StringComparison.Ordinal) ? '&' : '?') + query;

    private static long RoundDown(long value, long granularity) =>
        value <= 0 ? 0 : value / granularity * granularity;

    private static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
}
