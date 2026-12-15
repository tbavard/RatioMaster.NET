using RatioMaster.Core.Clients;

namespace RatioMaster.Core.Tests;

public class IdentityTemplateTests
{
    private static string Expand(string template, int seed = 7) => IdentityTemplate.Expand(template, new Random(seed));

    [Fact]
    public void Empty_template_gives_empty_string()
    {
        Assert.Equal(string.Empty, Expand(""));
    }

    [Fact]
    public void Template_without_directive_is_returned_as_is()
    {
        Assert.Equal("-AB1234-", Expand("-AB1234-"));
    }

    [Fact]
    public void Keeps_the_literal_prefix_and_generates_the_requested_length()
    {
        var id = Expand("-UT3320-$alphanumeric:12:false:false");

        Assert.StartsWith("-UT3320-", id);
        Assert.Equal(8 + 12, id.Length);
        Assert.All(id[8..], c => Assert.True(char.IsAsciiLetterOrDigit(c)));
    }

    [Fact]
    public void Numeric_only_uses_digits()
    {
        Assert.All(Expand("$numeric:20:false:false"), c => Assert.True(char.IsAsciiDigit(c)));
    }

    [Fact]
    public void Hex_respects_case()
    {
        var upper = Expand("$hex:64:false:true");
        Assert.Equal(upper.ToUpperInvariant(), upper);
        Assert.All(upper, c => Assert.True(char.IsAsciiHexDigit(c)));
    }

    [Fact]
    public void Alphanumeric_can_be_upper_cased()
    {
        var value = Expand("$alphanumeric:40:false:true");
        Assert.Equal(value.ToUpperInvariant(), value);
    }

    [Fact]
    public void Random_bytes_are_percent_encoded()
    {
        var id = Expand("-BC0120-$random:12:true:true");
        var body = id[8..];

        Assert.All(body, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c == '%'));
        Assert.Matches("^([A-Za-z0-9]|%[0-9A-F]{2})+$", body);
    }

    [Fact]
    public void Same_seed_gives_the_same_identity()
    {
        Assert.Equal(Expand("$alphanumeric:16:false:false", 3), Expand("$alphanumeric:16:false:false", 3));
        Assert.NotEqual(Expand("$alphanumeric:16:false:false", 3), Expand("$alphanumeric:16:false:false", 4));
    }

    [Theory]
    [InlineData("$alphanumeric:12")]
    [InlineData("$alphanumeric:x:false:false")]
    [InlineData("$alphanumeric:12:maybe:false")]
    public void Malformed_directives_are_rejected(string template)
    {
        Assert.Throws<FormatException>(() => Expand(template));
    }
}
