using System.Globalization;
using System.Text.RegularExpressions;

namespace RatioMaster.Core.Clients;

/// <summary>Identity values recovered from an announce request found in a running client.</summary>
public sealed record ClientIdentityHint(string? PeerId, string? Key, int? Port, int? NumWant);

public static partial class ClientMemoryScanner
{
    /// <summary>Extracts the identity from text containing an announce query string, or null when none is present.</summary>
    public static ClientIdentityHint? Extract(string text)
    {
        var peerId = Capture(PeerIdPattern(), text);
        var key = Capture(KeyPattern(), text);
        if (peerId is null && key is null)
        {
            return null;
        }

        return new ClientIdentityHint(peerId, key, ToInt(Capture(PortPattern(), text)), ToInt(Capture(NumWantPattern(), text)));
    }

    private static string? Capture(Regex pattern, string text)
    {
        var match = pattern.Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static int? ToInt(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    [GeneratedRegex("[?&]peer_id=(.+?)(?:[& ]|$)")]
    private static partial Regex PeerIdPattern();

    [GeneratedRegex("[?&]key=(.+?)(?:[& ]|$)")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"[?&]port=(\d+)")]
    private static partial Regex PortPattern();

    [GeneratedRegex(@"[?&]numwant=(\d+)")]
    private static partial Regex NumWantPattern();
}
