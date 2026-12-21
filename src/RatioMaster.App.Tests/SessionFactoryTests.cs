using Microsoft.Extensions.Logging.Abstractions;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Torrents;
using RatioMaster.Services;

namespace RatioMaster.App.Tests;

public class SessionFactoryTests
{
    private static readonly TorrentMetadata Torrent = TorrentMetadata.Parse(
        "d8:announce25:http://t.example/announce4:infod6:lengthi1000e4:name1:a12:piece lengthi16384e6:pieces20:aaaaaaaaaaaaaaaaaaaaee"u8.ToArray());

    private readonly FakeSettings _settings = new();
    private readonly SessionFactory _factory;

    public SessionFactoryTests() => _factory = new SessionFactory(_settings, ClientCatalog.LoadDefault(), NullLoggerFactory.Instance);

    private async Task<int> PortOf(string client, int customPort = 0)
    {
        await using var handle = _factory.Create(Torrent, new TorrentEntry { InfoHash = Torrent.InfoHashHex, ClientName = client, CustomPort = customPort });
        return handle.Session.Snapshot.Port;
    }

    [Fact]
    public async Task Every_torrent_of_a_client_announces_the_same_saved_port()
    {
        var first = await PortOf("uTorrent 3.6.0");
        var second = await PortOf("uTorrent 3.6.0");

        Assert.Equal(first, second);
        Assert.InRange(first, 10000, 64999);
        Assert.Equal(first, _settings.Current.ClientPorts["uTorrent 3.6.0"]);
        Assert.Equal(1, _settings.SaveCount);
    }

    [Fact]
    public async Task Each_client_has_its_own_port()
    {
        _settings.Current.ClientPorts["qBittorrent 5.3.1"] = 40000;

        Assert.Equal(40000, await PortOf("qBittorrent 5.3.1"));
        Assert.True(_settings.Current.ClientPorts.ContainsKey("Vuze 5.7.6.0") is false);
        await PortOf("Vuze 5.7.6.0");
        Assert.True(PortRanges.Contains("10000-45099,45111-65535", _settings.Current.ClientPorts["Vuze 5.7.6.0"]));
    }

    [Fact]
    public async Task A_saved_port_outside_the_client_ranges_is_drawn_again()
    {
        _settings.Current.ClientPorts["uTorrent 3.6.0"] = 2000;

        Assert.InRange(await PortOf("uTorrent 3.6.0"), 10000, 64999);
    }

    [Fact]
    public async Task A_custom_port_wins_and_is_not_saved()
    {
        Assert.Equal(6881, await PortOf("uTorrent 3.6.0", customPort: 6881));
        Assert.Empty(_settings.Current.ClientPorts);
    }
}
