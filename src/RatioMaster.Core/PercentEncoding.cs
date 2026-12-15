using System.Text;

namespace RatioMaster.Core;

public static class PercentEncoding
{
    public static string Encode(ReadOnlySpan<byte> bytes, bool upperCaseHex)
    {
        var digits = upperCaseHex ? "0123456789ABCDEF" : "0123456789abcdef";
        var builder = new StringBuilder(bytes.Length * 3);
        foreach (var value in bytes)
        {
            if (char.IsAsciiLetterOrDigit((char)value))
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
}
