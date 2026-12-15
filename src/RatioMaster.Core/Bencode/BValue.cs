using System.Collections;
using System.Text;

namespace RatioMaster.Core.Bencode;

public abstract record BValue
{
    public byte[] Encode()
    {
        using var stream = new MemoryStream();
        WriteTo(stream);
        return stream.ToArray();
    }

    internal abstract void WriteTo(Stream stream);
}

public sealed record BString(ReadOnlyMemory<byte> Value) : BValue
{
    public BString(string text)
        : this(Encoding.UTF8.GetBytes(text))
    {
    }

    public int Length => Value.Length;

    public string Text => Encoding.UTF8.GetString(Value.Span);

    /// <summary>Decodes byte-for-byte (one char per byte), which is lossless. Used for dictionary keys.</summary>
    public string Latin1 => Encoding.Latin1.GetString(Value.Span);

    public override string ToString() => Text;

    public bool Equals(BString? other) => other is not null && Value.Span.SequenceEqual(other.Value.Span);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(Value.Span);
        return hash.ToHashCode();
    }

    internal override void WriteTo(Stream stream)
    {
        stream.Write(Encoding.ASCII.GetBytes($"{Value.Length}:"));
        stream.Write(Value.Span);
    }
}

public sealed record BInteger(long Value) : BValue
{
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal override void WriteTo(Stream stream)
    {
        stream.Write(Encoding.ASCII.GetBytes($"i{ToString()}e"));
    }
}

public sealed record BList(IReadOnlyList<BValue> Items) : BValue, IEnumerable<BValue>
{
    public int Count => Items.Count;

    public BValue this[int index] => Items[index];

    public IEnumerator<BValue> GetEnumerator() => Items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(BList? other) => other is not null && Items.SequenceEqual(other.Items);

    public override int GetHashCode() => Items.Count;

    internal override void WriteTo(Stream stream)
    {
        stream.WriteByte((byte)'l');
        foreach (var item in Items)
        {
            item.WriteTo(stream);
        }

        stream.WriteByte((byte)'e');
    }
}

/// <summary>
/// A bencode dictionary. Keys are stored Latin-1 decoded so that binary keys
/// (such as the 20-byte info-hashes of a scrape reply) round-trip losslessly.
/// </summary>
public sealed record BDictionary : BValue
{
    private readonly IReadOnlyDictionary<string, BValue> _entries;

    public BDictionary(IReadOnlyDictionary<string, BValue> entries, ReadOnlyMemory<byte> raw = default)
    {
        _entries = entries;
        Raw = raw;
    }

    /// <summary>The exact bytes this dictionary was parsed from; empty for dictionaries built in code.</summary>
    public ReadOnlyMemory<byte> Raw { get; }

    public IEnumerable<string> Keys => _entries.Keys;

    public int Count => _entries.Count;

    public bool ContainsKey(string key) => _entries.ContainsKey(key);

    public bool TryGetValue(string key, out BValue value) => _entries.TryGetValue(key, out value!);

    public BValue? Get(string key) => _entries.GetValueOrDefault(key);

    public T? Get<T>(string key)
        where T : BValue => _entries.GetValueOrDefault(key) as T;

    public long? GetInteger(string key) => Get<BInteger>(key)?.Value;

    public string? GetString(string key) => Get<BString>(key)?.Text;

    public bool Equals(BDictionary? other) =>
        other is not null
        && _entries.Count == other._entries.Count
        && _entries.All(pair => other._entries.TryGetValue(pair.Key, out var value) && value.Equals(pair.Value));

    public override int GetHashCode() => _entries.Count;

    internal override void WriteTo(Stream stream)
    {
        stream.WriteByte((byte)'d');
        foreach (var (key, value) in _entries.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var keyBytes = Encoding.Latin1.GetBytes(key);
            stream.Write(Encoding.ASCII.GetBytes($"{keyBytes.Length}:"));
            stream.Write(keyBytes);
            value.WriteTo(stream);
        }

        stream.WriteByte((byte)'e');
    }
}
