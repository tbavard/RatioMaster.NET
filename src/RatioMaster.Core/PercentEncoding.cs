using System.Text;

namespace RatioMaster.Core;

public static class PercentEncoding
{
    /// <summary>Escapes every byte except letters, digits and the characters listed in <paramref name="unreserved"/>.</summary>
    public static string Encode(ReadOnlySpan<byte> bytes, bool upperCaseHex, string unreserved = "")
    {
        var digits = upperCaseHex ? "0123456789ABCDEF" : "0123456789abcdef";
        var builder = new StringBuilder(bytes.Length * 3);
        foreach (var value in bytes)
        {
            if (char.IsAsciiLetterOrDigit((char)value) || (value < 0x80 && unreserved.Contains((char)value, StringComparison.Ordinal)))
            {
                builder.Append((char)value);
            }
            else
            {
                builder.Append('%').Append(digits[value >> 4]).Append(digits[value & 0xF]);
            }
        }

        return builder.ToString();
    }

    /// <summary>Reverses <see cref="Encode"/>: "%xx" becomes one byte, any other char its Latin-1 byte.</summary>
    public static byte[] Decode(string text)
    {
        var bytes = new List<byte>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '%' && i + 2 < text.Length && Uri.IsHexDigit(text[i + 1]) && Uri.IsHexDigit(text[i + 2]))
            {
                bytes.Add(Convert.ToByte(text.Substring(i + 1, 2), 16));
                i += 2;
            }
            else
            {
                bytes.Add((byte)text[i]);
            }
        }

        return [.. bytes];
    }
}
