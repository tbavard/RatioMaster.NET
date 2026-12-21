using System.Globalization;
using System.Security.Cryptography;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Tests;

public class ClientProfileFidelityTests
{
    private const string Base36 = "0123456789abcdefghijklmnopqrstuvwxyz";

    private static readonly ClientCatalog Catalog = ClientCatalog.LoadDefault();

    public static TheoryData<string> ProfileNames()
    {
        var data = new TheoryData<string>();
        foreach (var profile in Catalog.Profiles)
        {
            data.Add(profile.Name);
        }

        return data;
    }

    private static ClientIdentity Identity(string client, int seed) => ClientIdentity.Generate(Catalog.GetOrDefault(client), new Random(seed));

    private static AnnounceParameters Parameters(ClientIdentity identity, AnnounceEvent announceEvent = AnnounceEvent.None, long left = 500) =>
        new(new Uri("http://t.example:2710/announce"), [.. Enumerable.Range(0, 20).Select(i => (byte)(i * 13))], identity,
            51413, 0, 0, left, 1000, 0, announceEvent, "10.1.2.3");

    [Theory]
    [MemberData(nameof(ProfileNames))]
    public void Every_profile_builds_a_twenty_byte_peer_id_and_a_clean_request(string name)
    {
        var profile = Catalog.GetOrDefault(name);
        for (var seed = 0; seed < 50; seed++)
        {
            var identity = ClientIdentity.Generate(profile, new Random(seed));
            Assert.Equal(20, PercentEncoding.Decode(identity.PeerId).Length);
            Assert.NotEmpty(identity.Key);

            var url = AnnounceUrlBuilder.BuildAnnounce(profile, Parameters(identity));
            Assert.DoesNotContain(url.OriginalString, c => c is '\\' or ' ' or '#' || c > '\x7e');
        }

        Assert.Contains("Host: {host}", profile.Headers, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Transmission 3.00", "-TR3000-")]
    [InlineData("Transmission 2.94", "-TR2940-")]
    public void Transmission_peer_ids_carry_its_check_character(string client, string prefix)
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var identity = Identity(client, seed);

            Assert.StartsWith(prefix, identity.PeerId);
            var suffix = identity.PeerId[prefix.Length..];
            Assert.Equal(12, suffix.Length);
            Assert.All(suffix, c => Assert.Contains(c, Base36));
            Assert.Equal(0, suffix.Sum(c => Base36.IndexOf(c, StringComparison.Ordinal)) % 36);

            Assert.Matches("^[0-9a-f]{1,8}$", identity.Key);
            Assert.InRange(long.Parse(identity.Key, NumberStyles.HexNumber, CultureInfo.InvariantCulture), 0, int.MaxValue);
        }
    }

    [Theory]
    [InlineData("uTorrent 3.6.0")]
    [InlineData("BitTorrent 7.11.0 (47255)")]
    public void UTorrent_peer_ids_end_with_the_sha1_of_what_comes_before(string client)
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var bytes = PercentEncoding.Decode(Identity(client, seed).PeerId);

            Assert.Equal(SHA1.HashData(bytes[..18])[..2], bytes[18..]);
            Assert.DoesNotContain((byte)0, bytes[10..18]);
        }
    }

    [Theory]
    [InlineData("qBittorrent 5.3.1", "-qB5310-")]
    [InlineData("qBittorrent 5.2.4", "-qB5240-")]
    [InlineData("Deluge 2.1.1", "-DE211s-")]
    public void Libtorrent_peer_ids_use_only_characters_that_need_no_escaping(string client, string prefix)
    {
        const string urlSafe = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_.!~*()";
        for (var seed = 0; seed < 100; seed++)
        {
            var peerId = Identity(client, seed).PeerId;

            Assert.StartsWith(prefix, peerId);
            Assert.All(peerId[prefix.Length..], c => Assert.Contains(c, urlSafe));
        }
    }

    [Fact]
    public void Random_peer_id_bytes_are_never_zero()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            Assert.DoesNotContain((byte)0, PercentEncoding.Decode(Identity("BitComet 1.20", seed).PeerId)[8..]);
        }
    }

    [Fact]
    public void A_seeding_vuze_asks_for_fewer_peers()
    {
        var profile = Catalog.GetOrDefault("Vuze 5.7.6.0");
        var identity = ClientIdentity.Generate(profile, new Random(1));

        Assert.Contains("numwant=75&", AnnounceUrlBuilder.BuildAnnounce(profile, Parameters(identity)).OriginalString);
        Assert.Contains("numwant=37&", AnnounceUrlBuilder.BuildAnnounce(profile, Parameters(identity, left: 0)).OriginalString);
    }

    [Fact]
    public void BitComet_2_keeps_its_numwant_and_its_local_address_on_every_announce()
    {
        var modern = Catalog.GetOrDefault("BitComet 2.22");
        var identity = ClientIdentity.Generate(modern, new Random(1));

        Assert.DoesNotContain("numwant=0&", AnnounceUrlBuilder.BuildAnnounce(modern, Parameters(identity, AnnounceEvent.Stopped)).OriginalString);
        Assert.Contains("localip=10.1.2.3", AnnounceUrlBuilder.BuildAnnounce(modern, Parameters(identity, AnnounceEvent.Started)).OriginalString);
    }

    [Fact]
    public void Older_bitcomet_leaves_its_local_address_out_of_the_started_announce()
    {
        var old = Catalog.GetOrDefault("BitComet 1.20");
        var identity = ClientIdentity.Generate(old, new Random(1));

        Assert.DoesNotContain("localip", AnnounceUrlBuilder.BuildAnnounce(old, Parameters(identity, AnnounceEvent.Started)).OriginalString);
        Assert.Contains("&natmapped=1&localip=10.1.2.3", AnnounceUrlBuilder.BuildAnnounce(old, Parameters(identity)).OriginalString);
        Assert.Contains("numwant=0&", AnnounceUrlBuilder.BuildAnnounce(old, Parameters(identity, AnnounceEvent.Stopped)).OriginalString);
    }

    [Fact]
    public void BitComet_writes_the_bare_host()
    {
        Assert.False(Catalog.GetOrDefault("BitComet 1.20").HostPort);
        Assert.True(Catalog.GetOrDefault("qBittorrent 5.2.4").HostPort);
    }

    [Fact]
    public void The_default_client_is_the_latest_qbittorrent()
    {
        var qBittorrent = Assert.Single(Catalog.Families, family => family.Name == "qBittorrent");

        Assert.Equal(ClientCatalog.DefaultClientName, qBittorrent.Versions[0].Name);
    }

    [Fact]
    public void Each_family_lists_its_latest_version_first()
    {
        foreach (var family in Catalog.Families)
        {
            var versions = family.Versions.Select(profile => Version.Parse(string.Concat(profile.DisplayVersion.Split(' ')[0].Where(c => char.IsDigit(c) || c == '.')))).ToList();
            Assert.Equal(versions.OrderByDescending(version => version), versions);
        }
    }

    [Theory]
    [InlineData("uTorrent 3.5.5", "uTorrent 3.6.0")]
    [InlineData("uTorrent 3.2.0", "uTorrent 3.6.0")]
    [InlineData("qBittorrent 5.0.3", "qBittorrent 5.3.1")]
    [InlineData("rTorrent 0.16.20", "rTorrent 0.16.30")]
    [InlineData("TRANSMISSION 2.92 (14714)", "Transmission 3.00")]
    [InlineData("Azureus 3.1.1.0", ClientCatalog.DefaultClientName)]
    [InlineData("uTorrentX 1.0", ClientCatalog.DefaultClientName)]
    [InlineData("", ClientCatalog.DefaultClientName)]
    public void A_removed_version_moves_to_the_latest_version_of_the_same_client(string removed, string expected) =>
        Assert.Equal(expected, Catalog.GetOrDefault(removed).Name);
}
