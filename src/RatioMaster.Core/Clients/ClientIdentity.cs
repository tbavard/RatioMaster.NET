using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace RatioMaster.Core.Clients;

/// <summary>
/// The per-run identity a client presents to trackers. Both values are already percent-encoded
/// and can be dropped as-is into a query string.
/// </summary>
public sealed record ClientIdentity(string PeerId, string Key)
{
    public static ClientIdentity Generate(ClientProfile profile, Random? random = null)
    {
        random ??= Random.Shared;
        return new ClientIdentity(
            IdentityTemplate.Expand(profile.PeerIDTemplate, random, profile.Unreserved),
            IdentityTemplate.Expand(profile.KeyTemplate, random, profile.Unreserved));
    }
}

/// <summary>
/// Expands templates such as "-UT3320-$alphanumeric:12:false:false": a literal prefix followed by
/// "$type:length:urlEncode:upperCase". Besides the plain character sets, "transmission" and "utorrent"
/// reproduce the check characters those clients put at the end of their peer id, and "hexrange" is
/// Transmission's key: a 31-bit number in hex, padded to the given length (0 for none).
/// </summary>
public static class IdentityTemplate
{
    private const string Alphanumeric = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private const string Digits = "0123456789";
    private const string HexDigits = "0123456789ABCDEF";
    private const string UrlSafe = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_.!~*()";
    private const string Base36 = "0123456789abcdefghijklmnopqrstuvwxyz";

    public static string Expand(string? template, Random random, string unreserved = "")
    {
        if (string.IsNullOrEmpty(template))
        {
            return string.Empty;
        }

        var dollar = template.IndexOf('$', StringComparison.Ordinal);
        if (dollar < 0)
        {
            return template;
        }

        var prefix = template[..dollar];
        var parts = template[(dollar + 1)..].Split(':');
        if (parts.Length < 4
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var length)
            || !bool.TryParse(parts[2], out var urlEncode)
            || !bool.TryParse(parts[3], out var upperCase))
        {
            throw new FormatException($"Invalid identity template '{template}'.");
        }

        var generated = Generate(parts[0], length, random, prefix);
        if (urlEncode)
        {
            return prefix + PercentEncoding.Encode(Encoding.Latin1.GetBytes(generated), upperCase, unreserved);
        }

        return prefix + (upperCase ? generated.ToUpperInvariant() : generated);
    }

    private static string Generate(string type, int length, Random random, string prefix) => type switch
    {
        "numeric" => Pick(Digits, length, random),
        "hex" => Pick(HexDigits, length, random),
        "urlsafe" => Pick(UrlSafe, length, random),
        "random" => new string(RandomBytes(length, random).Select(value => (char)value).ToArray()),
        "anybyte" => new string(Enumerable.Range(0, length).Select(_ => (char)random.Next(256)).ToArray()),
        "transmission" => Transmission(length, random),
        "utorrent" => UTorrent(length, random, prefix),
        "uint16" => random.Next(65536).ToString(CultureInfo.InvariantCulture),
        "hexrange" => Convert.ToString(random.Next(int.MaxValue), 16).PadLeft(length, '0'),
        _ => Pick(Alphanumeric, length, random),
    };

    /// <summary>Random bytes from 1 to 255, as real clients never put a NUL in their peer id.</summary>
    private static byte[] RandomBytes(int length, Random random) =>
        Enumerable.Range(0, length).Select(_ => (byte)random.Next(1, 256)).ToArray();

    /// <summary>Base-36 characters whose values add up to a multiple of 36, like Transmission's tr_peerIdInit.</summary>
    private static string Transmission(int length, Random random)
    {
        var chars = new char[length];
        var total = 0;
        for (var i = 0; i < length - 1; i++)
        {
            var value = random.Next(Base36.Length);
            total += value;
            chars[i] = Base36[value];
        }

        chars[^1] = Base36[(Base36.Length - (total % Base36.Length)) % Base36.Length];
        return new string(chars);
    }

    /// <summary>Random bytes followed by the first two bytes of the SHA-1 of everything before them, like uTorrent 3.x.</summary>
    private static string UTorrent(int length, Random random, string prefix)
    {
        var tail = RandomBytes(Math.Max(length - 2, 0), random);
        var hash = SHA1.HashData([.. PercentEncoding.Decode(prefix), .. tail]);
        return Encoding.Latin1.GetString([.. tail, .. hash[..Math.Min(length, 2)]]);
    }

    private static string Pick(string alphabet, int length, Random random) =>
        new(Enumerable.Range(0, length).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());
}
