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
