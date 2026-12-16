using Microsoft.Extensions.Logging;
using RatioMaster.Services;

namespace RatioMaster.App.Tests;

public class LogEntryTests
{
    private static readonly DateTime When = new(2026, 12, 15, 21, 37, 54);

    private static LogEntry Entry(string category, string message = "text", LogLevel level = LogLevel.Information) =>
        new(When, level, category, message);

    [Fact]
    public void A_torrent_line_is_recognized_by_its_category()
    {
        var entry = Entry("Torrent/Ubuntu.24.04.iso");

        Assert.Equal("Ubuntu.24.04.iso", entry.Source);
        Assert.Equal("Ubuntu.24.04.iso", entry.SourceLabel);
        Assert.True(entry.IsTorrent);
        Assert.False(entry.IsApplication);
    }

    [Theory]
    [InlineData("RatioMaster.ViewModels.TorrentsViewModel")]
    [InlineData("RatioMaster.App")]
    [InlineData("")]
    public void Everything_else_belongs_to_the_application(string category)
    {
        var entry = Entry(category);

        Assert.Equal(string.Empty, entry.Source);
        Assert.Equal("Application", entry.SourceLabel);
        Assert.True(entry.IsApplication);
        Assert.False(entry.IsTorrent);
    }

    [Fact]
    public void A_torrent_whose_name_looks_like_an_application_category_is_still_a_torrent()
    {
        Assert.True(Entry("Torrent/RatioMaster.Sample").IsTorrent);
    }

    [Theory]
    [InlineData(LogLevel.Information, "INFO", false, false)]
    [InlineData(LogLevel.Debug, "DEBUG", false, false)]
    [InlineData(LogLevel.Trace, "DEBUG", false, false)]
    [InlineData(LogLevel.Warning, "WARN", true, false)]
    [InlineData(LogLevel.Error, "ERROR", false, true)]
    [InlineData(LogLevel.Critical, "ERROR", false, true)]
    public void Levels_are_shown_as_short_labels_and_flags(LogLevel level, string text, bool warning, bool error)
    {
        var entry = Entry("x", level: level);

        Assert.Equal(text, entry.LevelText);
        Assert.Equal(warning, entry.IsWarning);
        Assert.Equal(error, entry.IsError);
        Assert.Equal(warning || error, entry.IsProblem);
    }

    [Fact]
    public void The_time_is_shown_without_the_date()
    {
        Assert.Equal("21:37:54", Entry("x").TimeText);
    }

    [Fact]
    public void A_copied_line_has_the_date_the_level_the_source_and_the_message()
    {
        Assert.Equal(
            "2026-12-15 21:37:54 WARN  [Ubuntu] Announce failed",
            Entry("Torrent/Ubuntu", "Announce failed", LogLevel.Warning).ToString());
        Assert.Equal(
            "2026-12-15 21:37:54 INFO  [Application] started",
            Entry("RatioMaster.App", "started").ToString());
    }
}

public class LogFilterTests
{
    private static LogEntry Line(string category, string message, LogLevel level = LogLevel.Information) =>
        new(DateTime.Now, level, category, message);

    private static readonly LogEntry AppInfo = Line("RatioMaster.App", "RatioMaster started");
    private static readonly LogEntry UbuntuInfo = Line("Torrent/Ubuntu.iso", "Announce (started) ok");
    private static readonly LogEntry UbuntuWarning = Line("Torrent/Ubuntu.iso", "Announce failed: 503", LogLevel.Warning);
    private static readonly LogEntry DocError = Line("Torrent/Documentary", "Boom", LogLevel.Error);

    [Fact]
    public void Everything_matches_without_filters()
    {
        foreach (var entry in new[] { AppInfo, UbuntuInfo, UbuntuWarning, DocError })
        {
            Assert.True(LogFilter.Matches(entry, LogFilter.AllSources, false, string.Empty));
            Assert.True(LogFilter.Matches(entry, null, false, null));
        }
    }

    [Fact]
    public void A_torrent_filter_keeps_only_that_torrent()
    {
        Assert.True(LogFilter.Matches(UbuntuInfo, "Ubuntu.iso", false, null));
        Assert.True(LogFilter.Matches(UbuntuWarning, "Ubuntu.iso", false, null));
        Assert.False(LogFilter.Matches(DocError, "Ubuntu.iso", false, null));
        Assert.False(LogFilter.Matches(AppInfo, "Ubuntu.iso", false, null));
    }

    [Fact]
    public void The_application_filter_keeps_only_application_lines()
    {
        Assert.True(LogFilter.Matches(AppInfo, LogEntry.ApplicationLabel, false, null));
        Assert.False(LogFilter.Matches(UbuntuInfo, LogEntry.ApplicationLabel, false, null));
    }

    [Fact]
    public void The_problem_filter_keeps_warnings_and_errors()
    {
        Assert.False(LogFilter.Matches(AppInfo, null, true, null));
        Assert.False(LogFilter.Matches(UbuntuInfo, null, true, null));
        Assert.True(LogFilter.Matches(UbuntuWarning, null, true, null));
        Assert.True(LogFilter.Matches(DocError, null, true, null));
    }

    [Theory]
    [InlineData("503", true)]
    [InlineData("FAILED", true)]
    [InlineData("  failed  ", true)]
    [InlineData("ubuntu", true)]
    [InlineData("nothing like this", false)]
    public void The_search_looks_in_the_message_and_the_torrent_name_ignoring_case(string search, bool expected)
    {
        Assert.Equal(expected, LogFilter.Matches(UbuntuWarning, null, false, search));
    }

    [Fact]
    public void Filters_combine()
    {
        Assert.True(LogFilter.Matches(UbuntuWarning, "Ubuntu.iso", true, "503"));
        Assert.False(LogFilter.Matches(UbuntuInfo, "Ubuntu.iso", true, "503"));
        Assert.False(LogFilter.Matches(UbuntuWarning, "Documentary", true, "503"));
        Assert.False(LogFilter.Matches(UbuntuWarning, "Ubuntu.iso", true, "404"));
    }

    [Fact]
    public void Blank_searches_are_ignored()
    {
        Assert.True(LogFilter.Matches(AppInfo, null, false, "   "));
    }
}

public class LogSourceColorsTests
{
    [Fact]
    public void Each_torrent_gets_a_color_in_order_of_appearance_and_keeps_it()
    {
        var colors = new LogSourceColors();

        Assert.Equal(0, colors.IndexFor("first"));
        Assert.Equal(1, colors.IndexFor("second"));
        Assert.Equal(2, colors.IndexFor("third"));
        Assert.Equal(1, colors.IndexFor("second"));
        Assert.Equal(0, colors.IndexFor("first"));
    }

    [Fact]
    public void Colors_are_reused_once_the_palette_is_exhausted()
    {
        var colors = new LogSourceColors();
        var indexes = Enumerable.Range(0, LogEntry.PaletteSize + 3).Select(i => colors.IndexFor("torrent " + i)).ToList();

        Assert.All(indexes, index => Assert.InRange(index, 0, LogEntry.PaletteSize - 1));
        Assert.Equal(indexes[0], indexes[LogEntry.PaletteSize]);
        Assert.Equal(LogEntry.PaletteSize, indexes.Distinct().Count());
    }

    [Fact]
    public void The_application_has_no_color_of_its_own_and_does_not_use_one_up()
    {
        var colors = new LogSourceColors();

        Assert.Equal(0, colors.IndexFor(string.Empty));
        Assert.Equal(0, colors.IndexFor("first"));
        Assert.Equal(1, colors.IndexFor("second"));
    }

    [Fact]
    public void Concurrent_use_gives_every_torrent_one_stable_color()
    {
        var colors = new LogSourceColors();
        var names = Enumerable.Range(0, LogEntry.PaletteSize).Select(i => "t" + i).ToArray();

        var results = new int[200, names.Length];
        Parallel.For(0, 200, run =>
        {
            for (var i = 0; i < names.Length; i++)
            {
                results[run, i] = colors.IndexFor(names[i]);
            }
        });

        for (var i = 0; i < names.Length; i++)
        {
            Assert.Single(Enumerable.Range(0, 200).Select(run => results[run, i]).Distinct());
        }

        Assert.Equal(names.Length, Enumerable.Range(0, names.Length).Select(i => results[0, i]).Distinct().Count());
    }
}
