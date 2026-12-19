namespace RatioMaster.Core.Clients;

public sealed class ClientProfile
{
    public required string Name { get; init; }

    public string? Family { get; init; }

    public string? Version { get; init; }

    public string HttpProtocol { get; init; } = "HTTP/1.1";

    /// <summary>Whether percent-escapes of the info-hash use upper-case hex digits.</summary>
    public bool HashUpperCase { get; init; }

    /// <summary>Template for the "key" parameter, e.g. "$numeric:5:false:false".</summary>
    public string KeyTemplate { get; init; } = string.Empty;

    /// <summary>Raw header lines separated by CRLF, sent in this order. "{host}" is replaced by the tracker host.</summary>
    public string Headers { get; init; } = string.Empty;

    /// <summary>Characters besides letters and digits that the client leaves unescaped in the info-hash and peer id.</summary>
    public string Unreserved { get; init; } = string.Empty;

    /// <summary>Whether "{host}" carries the port when it is not the default one; BitComet writes the bare host.</summary>
    public bool HostPort { get; init; } = true;

    /// <summary>Template for the peer id, e.g. "-UT3320-$alphanumeric:12:false:false".</summary>
    public string PeerIDTemplate { get; init; } = string.Empty;

    /// <summary>Query-string template using {infohash} {peerid} {port} {uploaded} {downloaded} {left} {numwant} {key} {localip} {event}.</summary>
    public string Query { get; init; } = string.Empty;

    public int DefNumWant { get; init; } = 200;

    /// <summary>Peers asked for once the torrent is complete, when the client asks for fewer (Vuze); null keeps <see cref="DefNumWant"/>.</summary>
    public int? SeedingNumWant { get; init; }

    /// <summary>Whether the stopped announce keeps the usual numwant instead of 0 (BitComet 2.x).</summary>
    public bool KeepNumWantOnStop { get; init; }

    /// <summary>Whether "&amp;natmapped=1&amp;localip=" is also sent with the started announce; older BitComet versions leave it out.</summary>
    public bool LocalIpOnStart { get; init; }

    /// <summary>Minutes after which the client draws a new key (uTorrent); 0 keeps the same key for the whole run.</summary>
    public int KeyRefreshMinutes { get; init; }

    /// <summary>Ranges the client picks its listening port from, e.g. "10000-64999"; empty for any port.</summary>
    public string PortRanges { get; init; } = string.Empty;

    /// <summary>True when the identity can be read from the memory of the running client.</summary>
    public bool Parse { get; init; }

    public string? SearchString { get; init; }

    public string? ProcessName { get; init; }

    public long StartOffset { get; init; }

    public long MaxOffset { get; init; }

    public string DisplayVersion => Version ?? string.Empty;

    public override string ToString() => Name;
}

public sealed record ClientFamily(string Name, IReadOnlyList<ClientProfile> Versions);
