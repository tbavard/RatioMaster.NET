using RatioMaster.Core.Engine;

namespace RatioMaster.Core.Tests;

public class TransferStateTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static TransferState Create(long total = 1_000_000, double percent = 0, long up = 1000, long down = 500) =>
        new(total, percent, up, down, new Random(1));

    [Fact]
    public void Starts_from_the_initial_percentage()
    {
        var state = Create(percent: 25);

        Assert.Equal(0, state.Downloaded);
        Assert.Equal(750_000, state.Left);
        Assert.False(state.IsSeeding);
    }

    [Fact]
    public void A_complete_torrent_starts_with_nothing_downloaded_and_nothing_left()
    {
        var state = Create(percent: 100);

        Assert.Equal(0, state.Downloaded);
        Assert.Equal(0, state.Left);
        Assert.True(state.IsSeeding);
    }

    [Fact]
    public void Only_the_missing_part_is_downloaded_before_the_torrent_completes()
    {
        var state = Create(percent: 99.9, down: 5000);

        var completed = state.Advance(Second);

        Assert.True(completed);
        Assert.Equal(1000, state.Downloaded);
        Assert.Equal(0, state.Left);
        Assert.Equal(0, state.DownloadRate);
    }

    [Fact]
    public void Advances_proportionally_to_elapsed_time()
    {
        var state = Create();

        state.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(10_000, state.Uploaded);
        Assert.Equal(5_000, state.Downloaded);
        Assert.Equal(995_000, state.Left);
    }

    [Fact]
    public void Completing_the_download_is_reported_once_and_clamps_counters()
    {
        var state = Create(total: 1000, down: 600);

        Assert.False(state.Advance(Second));
        Assert.True(state.Advance(Second));
        Assert.False(state.Advance(Second));

        Assert.Equal(1000, state.Downloaded);
        Assert.Equal(0, state.Left);
        Assert.Equal(0, state.DownloadRate);
        Assert.True(state.IsSeeding);
    }

    [Fact]
    public void A_seeder_keeps_uploading_without_downloading()
    {
        var state = Create(percent: 100);

        Assert.False(state.Advance(Second));

        Assert.Equal(1000, state.Uploaded);
        Assert.Equal(0, state.Downloaded);
    }

    [Fact]
    public void Suspended_upload_adds_nothing()
    {
        var state = Create();
        state.UploadSuspended = true;

        state.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(0, state.Uploaded);
        Assert.Equal(2_500, state.Downloaded);
    }

    [Fact]
    public void Jitter_adds_kibibytes_within_range()
    {
        var state = Create(up: 0);
        state.UploadJitter = new RateJitter(5, 10);

        for (var i = 0; i < 50; i++)
        {
            var before = state.Uploaded;
            state.Advance(Second);
            var gained = state.Uploaded - before;
            Assert.InRange(gained, 5 * 1024, 10 * 1024 - 1);
        }
    }

    [Fact]
    public void Current_rates_report_what_was_really_added_including_the_variation()
    {
        var state = Create(up: 1000, down: 500);
        state.UploadJitter = new RateJitter(5, 10);

        state.Advance(Second);

        Assert.InRange(state.CurrentUploadRate, 1000 + (5 * 1024), 1000 + (10 * 1024) - 1);
        Assert.Equal(state.Uploaded, state.CurrentUploadRate);
        Assert.Equal(500, state.CurrentDownloadRate);
    }

    [Fact]
    public void Current_rates_are_zero_when_upload_is_paused_and_when_seeding()
    {
        var state = Create(percent: 100);
        state.UploadSuspended = true;

        state.Advance(Second);

        Assert.Equal(0, state.CurrentUploadRate);
        Assert.Equal(0, state.CurrentDownloadRate);
    }

    [Fact]
    public void Jitter_bounds_can_be_given_in_any_order()
    {
        var state = Create(up: 0);
        state.UploadJitter = new RateJitter(10, 5);

        state.Advance(Second);

        Assert.InRange(state.Uploaded, 5 * 1024, 10 * 1024);
    }

    [Fact]
    public void Non_positive_elapsed_time_changes_nothing()
    {
        var state = Create();

        state.Advance(TimeSpan.Zero);
        state.Advance(TimeSpan.FromSeconds(-3));

        Assert.Equal(0, state.Uploaded);
    }

    [Fact]
    public void Empty_torrent_is_a_seeder()
    {
        Assert.True(Create(total: 0).IsSeeding);
    }
}
