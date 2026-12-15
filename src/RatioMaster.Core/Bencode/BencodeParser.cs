using System.Globalization;

namespace RatioMaster.Core.Bencode;

public static class BencodeParser
{
    private const int MaxDepth = 64;

    public static BValue Parse(ReadOnlyMemory<byte> data)
    {
        var reader = new Reader(data);
        var value = reader.ReadValue(0);
        if (reader.Position != data.Length)
        {
            throw new BencodeException("Unexpected data after the root value", reader.Position);
        }

        return value;
    }

    public static BDictionary ParseDictionary(ReadOnlyMemory<byte> data) =>
        Parse(data) as BDictionary ?? throw new BencodeException("Root value is not a dictionary", 0);

    public static bool TryParse(ReadOnlyMemory<byte> data, out BValue? value)
    {
        try
        {
            value = Parse(data);
            return true;
        }
        catch (BencodeException)
        {
            value = null;
            return false;
        }
    }

    private sealed class Reader(ReadOnlyMemory<byte> data)
    {
        public int Position { get; private set; }

        public BValue ReadValue(int depth)
        {
            if (depth > MaxDepth)
            {
                throw new BencodeException("Nesting is too deep", Position);
            }

            return Peek() switch
            {
                (byte)'d' => ReadDictionary(depth),
                (byte)'l' => ReadList(depth),
                (byte)'i' => ReadInteger(),
                >= (byte)'0' and <= (byte)'9' => ReadString(),
                _ => throw new BencodeException($"Unexpected byte 0x{Peek():X2}", Position),
            };
        }

        private byte Peek() =>
            Position < data.Length ? data.Span[Position] : throw new BencodeException("Unexpected end of data", Position);

        private BDictionary ReadDictionary(int depth)
        {
            var start = Position;
            Position++;
            var entries = new Dictionary<string, BValue>(StringComparer.Ordinal);
            while (Peek() != (byte)'e')
            {
                if (Peek() is < (byte)'0' or > (byte)'9')
                {
                    throw new BencodeException("Dictionary key must be a string", Position);
                }

                var key = ReadString().Latin1;
                entries[key] = ReadValue(depth + 1);
            }

            Position++;
            return new BDictionary(entries, data.Slice(start, Position - start));
        }

        private BList ReadList(int depth)
        {
            Position++;
            var items = new List<BValue>();
            while (Peek() != (byte)'e')
            {
                items.Add(ReadValue(depth + 1));
            }

            Position++;
            return new BList(items);
        }

        private BInteger ReadInteger()
        {
            var start = Position;
            Position++;
            var end = data.Span[Position..].IndexOf((byte)'e');
            if (end < 0)
            {
                throw new BencodeException("Unterminated integer", start);
            }

            var digits = data.Span.Slice(Position, end);
            var text = System.Text.Encoding.ASCII.GetString(digits);
            var leadingZero = digits.Length > 1 && digits[0] == (byte)'0';
            var negativeLeadingZero = digits.Length > 1 && digits[0] == (byte)'-' && digits[1] == (byte)'0';
            if (digits.IsEmpty
                || leadingZero
                || negativeLeadingZero
                || !long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
            {
                throw new BencodeException($"Invalid integer '{text}'", start);
            }

            Position += end + 1;
            return new BInteger(number);
        }

        private BString ReadString()
        {
            var start = Position;
            var colon = data.Span[Position..].IndexOf((byte)':');
            if (colon <= 0 || colon > 10)
            {
                throw new BencodeException("Invalid string length prefix", start);
            }

            var prefix = System.Text.Encoding.ASCII.GetString(data.Span.Slice(Position, colon));
            if ((prefix.Length > 1 && prefix[0] == '0')
                || !int.TryParse(prefix, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
            {
                throw new BencodeException($"Invalid string length '{prefix}'", start);
            }

            Position += colon + 1;
            if (length > data.Length - Position)
            {
                throw new BencodeException("String is longer than the remaining data", start);
            }

            var value = data.Slice(Position, length);
            Position += length;
            return new BString(value);
        }
    }
}
