using RatioMaster.Core.Updates;

namespace RatioMaster.Core.Tests;

public class SemanticVersionTests
{
    [Theory]
    [InlineData("2.0.0", "2.0.0")]
    [InlineData("v2.1.3", "2.1.3")]
    [InlineData("V2.1.3", "2.1.3")]
    [InlineData("2", "2.0.0")]
    [InlineData("2.5", "2.5.0")]
    [InlineData("2.0.0-beta.1", "2.0.0-beta.1")]
    [InlineData("v2.0.0-rc.2+abc123", "2.0.0-rc.2")]
    [InlineData("2.0.0+3389d819a674f369", "2.0.0")]
    [InlineData("  1.2.3  ", "1.2.3")]
    public void Parses_common_forms(string text, string expected)
    {
        Assert.Equal(expected, SemanticVersion.Parse(text).ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("latest")]
    [InlineData("1.2.3.4")]
    [InlineData("1..3")]
    [InlineData("a.b.c")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-beta..1")]
    [InlineData("1.2.3-be ta")]
    [InlineData("-1.0.0")]
    public void Rejects_invalid_versions(string text)
    {
        Assert.False(SemanticVersion.TryParse(text, out var version));
        Assert.Null(version);
        Assert.Throws<FormatException>(() => SemanticVersion.Parse(text));
    }

    [Fact]
    public void Null_is_not_a_version()
    {
        Assert.False(SemanticVersion.TryParse(null, out _));
    }

    [Fact]
    public void Follows_the_precedence_order_of_the_specification()
    {
        var ordered = new[]
        {
            "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0",
            "1.0.1", "1.1.0", "2.0.0",
        };

        var shuffled = ordered.Reverse().Select(SemanticVersion.Parse).OrderBy(version => version).Select(version => version.ToString());

        Assert.Equal(ordered, shuffled);
    }

    [Fact]
    public void Numbers_are_compared_as_numbers_not_text()
    {
        Assert.True(SemanticVersion.Parse("1.10.0") > SemanticVersion.Parse("1.9.0"));
        Assert.True(SemanticVersion.Parse("2.0.0-beta.11") > SemanticVersion.Parse("2.0.0-beta.2"));
    }

    [Fact]
    public void A_release_is_newer_than_its_pre_release()
    {
        Assert.True(SemanticVersion.Parse("2.0.0") > SemanticVersion.Parse("2.0.0-beta.1"));
        Assert.True(SemanticVersion.Parse("2.0.0-beta.1") < SemanticVersion.Parse("2.0.0"));
    }

    [Fact]
    public void Build_metadata_does_not_change_equality()
    {
        Assert.Equal(SemanticVersion.Parse("2.0.0+abc"), SemanticVersion.Parse("2.0.0+def"));
        Assert.Equal(SemanticVersion.Parse("2.0.0").GetHashCode(), SemanticVersion.Parse("v2.0.0+x").GetHashCode());
        Assert.False(SemanticVersion.Parse("2.0.0").Equals(SemanticVersion.Parse("2.0.1")));
    }

    [Fact]
    public void Flags_pre_releases()
    {
        Assert.True(SemanticVersion.Parse("2.0.0-beta.1").IsPreRelease);
        Assert.False(SemanticVersion.Parse("2.0.0").IsPreRelease);
    }
}
