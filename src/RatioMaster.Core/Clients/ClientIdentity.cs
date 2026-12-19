using System.Globalization;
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
/// "$type:length:urlEncode:upperCase".
/// </summary>
public static class IdentityTemplate
{
    private const string Alphanumeric = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private const string Digits = "0123456789";
    private const string HexDigits = "0123456789ABCDEF";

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

        var generated = Generate(parts[0], length, random);
        if (urlEncode)
        {
            return prefix + PercentEncoding.Encode(Encoding.Latin1.GetBytes(generated), upperCase, unreserved);
        }

        return prefix + (upperCase ? generated.ToUpperInvariant() : generated);
    }

    private static string Generate(string type, int length, Random random) => type switch
    {
        "numeric" => Pick(Digits, length, random),
        "hex" => Pick(HexDigits, length, random),
        "random" => new string(Enumerable.Range(0, length).Select(_ => (char)random.Next(255)).ToArray()),
        _ => Pick(Alphanumeric, length, random),
    };

    private static string Pick(string alphabet, int length, Random random) =>
        new(Enumerable.Range(0, length).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());
}
