using RatioMaster.Core.Clients;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Core.Tests;

public class AnnounceUrlBuilderTests
{
    private static readonly ClientProfile Profile = new()
    {
        Name = "Test 1.0",
        HashUpperCase = true,
        DefNumWant = 50,
        Query = "info_hash={infohash}&peer_id={peerid}&port={port}&uploaded={uploaded}&downloaded={downloaded}&left={left}&numwant={numwant}&key={key}&ip={localip}{event}",
    };

    private static readonly byte[] InfoHash = [0x00, 0x41, 0xFF, 0x2D, 0x7A, 0x80];

    private static AnnounceParameters Parameters(
        long uploaded = 0,
        long downloaded = 0,
        long left = 1000,
        long total = 1000,
        int numWant = 0,
        AnnounceEvent announceEvent = AnnounceEvent.None,
        string tracker = "http://t.example/announce",
        byte[]? trackerId = null) =>
        new(new Uri(tracker), InfoHash, new ClientIdentity("-TS0100-abc", "KEY1"), 51413, uploaded, downloaded, left, total, numWant, announceEvent, "10.1.2.3", trackerId);

    [Fact]
    public void The_tracker_id_is_sent_back_escaped()
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(trackerId: [0x61, 0x20, 0xFF])).OriginalString;

        Assert.EndsWith("&trackerid=a%20%ff", url, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("trackerid", AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters()).OriginalString);
    }

    [Fact]
    public void Substitutes_every_placeholder()
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(numWant: 30)).AbsoluteUri;

        Assert.Equal(
            "http://t.example/announce?info_hash=%00A%FF-z%80&peer_id=-TS0100-abc&port=51413&uploaded=0&downloaded=0&left=1000&numwant=30&key=KEY1&ip=10.1.2.3",
            url);
    }

    [Fact]
    public void Hash_escapes_follow_the_profile_casing()
    {
        var lower = new ClientProfile { Name = "x", HashUpperCase = false, Query = "h={infohash}" };
        var url = AnnounceUrlBuilder.BuildAnnounce(lower, Parameters()).AbsoluteUri;

        Assert.EndsWith("h=%00A%ff-z%80", url);
    }

    [Theory]
    [InlineData(AnnounceEvent.None, "")]
    [InlineData(AnnounceEvent.Started, "&event=started")]
    [InlineData(AnnounceEvent.Stopped, "&event=stopped")]
    [InlineData(AnnounceEvent.Completed, "&event=completed")]
    public void Event_fragment_is_appended(AnnounceEvent announceEvent, string expected)
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(announceEvent: announceEvent)).AbsoluteUri;
        Assert.EndsWith("&ip=10.1.2.3" + expected, url);
    }

    [Fact]
    public void Uploaded_and_downloaded_are_rounded_down_to_client_granularity()
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(uploaded: 0x4000 * 3 + 5, downloaded: 0x4000 * 2 + 3, left: 0x4000 * 4, total: 0x4000 * 8)).AbsoluteUri;

        Assert.Contains($"uploaded={0x4000 * 3}&", url);
        Assert.Contains($"downloaded={0x4000 * 2}&", url);
        Assert.Contains($"left={0x4000 * 4}&", url);
    }

    [Fact]
    public void Left_stays_zero_once_complete()
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(downloaded: 1000, left: 0)).AbsoluteUri;
        Assert.Contains("left=0&", url);
    }

    [Fact]
    public void Zero_numwant_falls_back_to_the_client_default_except_when_stopping()
    {
        Assert.Contains("numwant=50&", AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(numWant: 0)).AbsoluteUri);
        Assert.Contains("numwant=0&", AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(numWant: 0, announceEvent: AnnounceEvent.Stopped)).AbsoluteUri);
    }

    [Fact]
    public void The_tracker_address_and_the_escaping_are_kept_as_written()
    {
        var profile = new ClientProfile { Name = "x", Query = "info_hash={infohash}", Unreserved = "-._~" };
        var parameters = Parameters(tracker: "http://t.example/a%2Db/announce?pk=x%2Fy") with { InfoHash = [0x2D, 0x2E, 0x21, 0x7E, 0x80] };

        var url = AnnounceUrlBuilder.BuildAnnounce(profile, parameters);

        Assert.Equal("http://t.example/a%2Db/announce?pk=x%2Fy&info_hash=-.%21~%80", url.OriginalString);
    }

    [Fact]
    public void Without_unreserved_characters_every_symbol_is_escaped()
    {
        var profile = new ClientProfile { Name = "x", Query = "info_hash={infohash}", HashUpperCase = true };
        var parameters = Parameters() with { InfoHash = [0x2D, 0x2E, 0x5F, 0x7E] };

        Assert.EndsWith("info_hash=%2D%2E%5F%7E", AnnounceUrlBuilder.BuildAnnounce(profile, parameters).OriginalString);
    }

    [Fact]
    public void A_partly_complete_torrent_announces_only_what_is_missing()
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(downloaded: 0, left: 750, total: 1000)).AbsoluteUri;

        Assert.Contains("downloaded=0&left=750&", url);
    }

    [Fact]
    public void A_stopped_announce_asks_for_no_peers_whatever_the_setting_says()
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(numWant: 137, announceEvent: AnnounceEvent.Stopped)).AbsoluteUri;

        Assert.Contains("numwant=0&", url);
    }

    [Fact]
    public void Existing_query_string_on_the_tracker_is_extended()
    {
        var url = AnnounceUrlBuilder.BuildAnnounce(Profile, Parameters(tracker: "http://t.example/announce?passkey=abc")).AbsoluteUri;
        Assert.StartsWith("http://t.example/announce?passkey=abc&info_hash=", url);
    }

    [Fact]
    public void Scrape_url_replaces_announce_with_scrape()
    {
        var url = AnnounceUrlBuilder.BuildScrape(Profile, new Uri("http://t.example/x/announce.php?pk=1"), InfoHash);

        Assert.Equal("http://t.example/x/scrape.php?pk=1&info_hash=%00A%FF-z%80", url!.AbsoluteUri);
    }

    [Fact]
    public void Scrape_url_is_unavailable_for_other_tracker_paths()
    {
        Assert.Null(AnnounceUrlBuilder.BuildScrape(Profile, new Uri("http://t.example/tracker"), InfoHash));
        Assert.Null(AnnounceUrlBuilder.BuildScrape(Profile, new Uri("http://t.example/ann"), InfoHash));
    }
}
