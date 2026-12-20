using System.Text;
using RatioMaster.Core.Clients;

namespace RatioMaster.Core.Tests;

public class ClientCatalogTests
{
    private static readonly ClientCatalog Catalog = ClientCatalog.LoadDefault();
    private static readonly string[] HttpVersions = ["HTTP/1.0", "HTTP/1.1"];

    public static TheoryData<string> AllClients()
    {
        var data = new TheoryData<string>();
        foreach (var profile in Catalog.Profiles)
        {
            data.Add(profile.Name);
        }

        return data;
    }

    [Fact]
    public void Default_catalog_contains_the_default_client()
    {
        Assert.True(Catalog.TryGet(ClientCatalog.DefaultClientName, out var profile));
        Assert.Equal("qBittorrent", profile.Family);
    }

    [Fact]
    public void Lookup_is_case_insensitive_and_falls_back_to_default()
    {
        Assert.Equal("uTorrent 3.3.2", Catalog.GetOrDefault("UTORRENT 3.3.2").Name);
        Assert.Equal(ClientCatalog.DefaultClientName, Catalog.GetOrDefault("does not exist").Name);
    }

    [Fact]
    public void Families_group_versions()
    {
        var comet = Catalog.FindFamily("bitcomet");

        Assert.NotNull(comet);
        Assert.True(comet.Versions.Count > 1);
        Assert.All(comet.Versions, version => Assert.Equal("BitComet", version.Family));
    }

    [Fact]
    public void Names_are_unique()
    {
        var names = Catalog.Profiles.Select(profile => profile.Name).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [MemberData(nameof(AllClients))]
    public void Every_profile_has_a_usable_query_and_identity(string name)
    {
        var profile = Catalog.GetOrDefault(name);
        var identity = ClientIdentity.Generate(profile, new Random(1));

        foreach (var placeholder in new[] { "{infohash}", "{peerid}", "{port}", "{uploaded}", "{downloaded}", "{left}", "{key}", "{event}" })
        {
            Assert.Contains(placeholder, profile.Query);
        }

        Assert.DoesNotContain("event={event}", profile.Query);
        Assert.NotEmpty(identity.PeerId);
        Assert.NotEmpty(profile.Headers);
        Assert.Contains(profile.HttpProtocol, HttpVersions);
    }

    [Fact]
    public void Load_reads_custom_json()
    {
        const string json = """[{"Name":"X 1.0","Query":"a={infohash}","PeerIDTemplate":"-X1000-$hex:4:false:true"}]""";
        var catalog = ClientCatalog.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));

        Assert.Equal("X 1.0", Assert.Single(catalog.Profiles).Name);
        Assert.Equal("X 1.0", Assert.Single(catalog.Families).Name);
    }

    [Fact]
    public void The_embedded_json_text_loads_back_to_the_same_catalog()
    {
        var json = ClientCatalog.ReadEmbeddedJson();
        var reloaded = ClientCatalog.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));

        Assert.Equal(Catalog.Profiles.Select(p => p.Name), reloaded.Profiles.Select(p => p.Name));
    }

    [Fact]
    public void An_empty_catalog_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => ClientCatalog.Load(new MemoryStream("[]"u8.ToArray())));
    }
}
