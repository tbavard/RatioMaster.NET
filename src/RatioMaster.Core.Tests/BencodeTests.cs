using System.Text;
using RatioMaster.Core.Bencode;

namespace RatioMaster.Core.Tests;

public class BencodeTests
{
    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);

    [Fact]
    public void Parses_integers()
    {
        Assert.Equal(42, ((BInteger)BencodeParser.Parse(Bytes("i42e"))).Value);
        Assert.Equal(-7, ((BInteger)BencodeParser.Parse(Bytes("i-7e"))).Value);
        Assert.Equal(0, ((BInteger)BencodeParser.Parse(Bytes("i0e"))).Value);
    }

    [Theory]
    [InlineData("i03e")]
    [InlineData("i-0e")]
    [InlineData("i+5e")]
    [InlineData("ie")]
    [InlineData("i12")]
    [InlineData("i1x2e")]
    public void Rejects_invalid_integers(string input)
    {
        Assert.Throws<BencodeException>(() => BencodeParser.Parse(Bytes(input)));
    }

    [Fact]
    public void Parses_strings_including_binary_content()
    {
        var value = (BString)BencodeParser.Parse(new byte[] { (byte)'3', (byte)':', 0x00, 0xFF, 0x80 });
        Assert.Equal(new byte[] { 0x00, 0xFF, 0x80 }, value.Value.ToArray());
    }

    [Theory]
    [InlineData("5:abc")]
    [InlineData("03:abc")]
    [InlineData(":abc")]
    [InlineData("99999999999:a")]
    public void Rejects_invalid_strings(string input)
    {
        Assert.Throws<BencodeException>(() => BencodeParser.Parse(Bytes(input)));
    }

    [Fact]
    public void Parses_nested_structures()
    {
        var root = BencodeParser.ParseDictionary(Bytes("d1:ai1e1:bl3:foo3:bare1:cd1:xi2eee"));

        Assert.Equal(1, root.GetInteger("a"));
        Assert.Equal(["foo", "bar"], root.Get<BList>("b")!.Select(item => ((BString)item).Text));
        Assert.Equal(2, root.Get<BDictionary>("c")!.GetInteger("x"));
    }

    [Fact]
    public void Keeps_the_exact_bytes_of_each_dictionary()
    {
        var source = Bytes("d1:bi1e1:ai2ee");
        var root = BencodeParser.ParseDictionary(source);

        Assert.Equal(source, root.Raw.ToArray());
        Assert.NotEqual(source, root.Encode());
    }

    [Fact]
    public void Encoding_sorts_keys_and_round_trips()
    {
        var root = BencodeParser.ParseDictionary(Bytes("d1:bi1e1:ai2ee"));
        Assert.Equal("d1:ai2e1:bi1ee", Encoding.ASCII.GetString(root.Encode()));
        Assert.Equal(root, BencodeParser.ParseDictionary(root.Encode()));
    }

    [Fact]
    public void Binary_dictionary_keys_survive()
    {
        var key = Enumerable.Range(0, 20).Select(i => (byte)(i * 13)).ToArray();
        var data = Bytes("d20:").Concat(key).Concat(Bytes("i1ee")).ToArray();

        var root = BencodeParser.ParseDictionary(data);

        Assert.Equal(1, root.GetInteger(Encoding.Latin1.GetString(key)));
        Assert.Equal(data, root.Encode());
    }

    [Theory]
    [InlineData("")]
    [InlineData("d")]
    [InlineData("l")]
    [InlineData("di1ei2ee")]
    [InlineData("x")]
    public void Rejects_malformed_documents(string input)
    {
        Assert.Throws<BencodeException>(() => BencodeParser.Parse(Bytes(input)));
    }

    [Fact]
    public void Rejects_excessive_nesting()
    {
        var input = new string('l', 200) + new string('e', 200);
        Assert.Throws<BencodeException>(() => BencodeParser.Parse(Bytes(input)));
    }

    [Fact]
    public void Bytes_after_the_root_value_are_ignored()
    {
        var root = BencodeParser.ParseDictionary(Bytes("d1:ai1ee\r\n"));

        Assert.Equal(1, root.GetInteger("a"));
    }

    [Fact]
    public void ParseDictionary_rejects_other_root_types()
    {
        Assert.Throws<BencodeException>(() => BencodeParser.ParseDictionary(Bytes("i1e")));
    }

    [Fact]
    public void TryParse_reports_failure_without_throwing()
    {
        Assert.False(BencodeParser.TryParse(Bytes("garbage"), out var value));
        Assert.Null(value);
        Assert.True(BencodeParser.TryParse(Bytes("i1e"), out value));
    }
}
