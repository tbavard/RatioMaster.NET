using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using RatioMaster.Core.Clients;
using RatioMaster.Services;

namespace RatioMaster.App.Tests;

public sealed class ClientCatalogLoaderTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private ClientCatalog Load(string? path = null) =>
        ClientCatalogLoader.Load(NullLogger.Instance, path ?? _dir.File("clients.json"));

    [Fact]
    public void The_built_in_catalog_is_used_without_a_user_file()
    {
        Assert.Equal(ClientCatalog.LoadDefault().Profiles.Count, Load().Profiles.Count);
    }

    [Fact]
    public void A_user_file_replaces_the_built_in_catalog()
    {
        File.WriteAllText(_dir.File("clients.json"), """[{"Name":"Mine 1.0","Query":"x={infohash}"}]""");

        Assert.Equal("Mine 1.0", Assert.Single(Load().Profiles).Name);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("""[{"Query":"missing name"}]""")]
    public void An_unusable_user_file_falls_back_to_the_built_in_catalog(string content)
    {
        File.WriteAllText(_dir.File("clients.json"), content);

        Assert.Equal(ClientCatalog.LoadDefault().Profiles.Count, Load().Profiles.Count);
    }

    [Fact]
    public void EnsureUserFile_creates_an_editable_copy_of_the_built_in_catalog()
    {
        var path = ClientCatalogLoader.EnsureUserFile(_dir.File("sub/clients.json"));

        Assert.True(File.Exists(path));
        Assert.Equal(ClientCatalog.LoadDefault().Profiles.Count, Load(path).Profiles.Count);
    }

    [Fact]
    public void EnsureUserFile_never_overwrites_the_users_edits()
    {
        var path = _dir.File("clients.json");
        File.WriteAllText(path, "edited");

        ClientCatalogLoader.EnsureUserFile(path);

        Assert.Equal("edited", File.ReadAllText(path));
    }
}

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void Only_the_first_process_owns_the_instance()
    {
        var name = "RatioMasterTest" + Guid.NewGuid().ToString("N");
        using var first = new SingleInstanceGuard(name);
        using var second = new SingleInstanceGuard(name);

        Assert.True(first.IsFirstInstance);
        Assert.False(second.IsFirstInstance);
    }

    [Fact]
    public async Task A_second_start_asks_the_first_one_to_show_itself()
    {
        var name = "RatioMasterTest" + Guid.NewGuid().ToString("N");
        using var first = new SingleInstanceGuard(name);
        var activated = new TaskCompletionSource();
        first.ActivationRequested += () => activated.TrySetResult();

        using var second = new SingleInstanceGuard(name);
        second.SignalFirstInstance();

        await activated.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Different_names_do_not_interfere()
    {
        using var a = new SingleInstanceGuard("RatioMasterTestA" + Guid.NewGuid().ToString("N"));
        using var b = new SingleInstanceGuard("RatioMasterTestB" + Guid.NewGuid().ToString("N"));

        Assert.True(a.IsFirstInstance);
        Assert.True(b.IsFirstInstance);
    }
}

public class FormattingTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(-5, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1.00 KiB")]
    [InlineData(1536, "1.50 KiB")]
    [InlineData(5L * 1024 * 1024, "5.00 MiB")]
    [InlineData(12_610_000, "12.0 MiB")]
    [InlineData(670_720, "655 KiB")]
    [InlineData(3L * 1024 * 1024 * 1024, "3.00 GiB")]
    public void ByteSize_picks_the_right_unit(long bytes, string expected)
    {
        Assert.Equal(expected, ByteSize.Format(bytes));
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(59, "00:59")]
    [InlineData(61, "01:01")]
    [InlineData(3599, "59:59")]
    [InlineData(3661, "1:01:01")]
    [InlineData(-10, "00:00")]
    public void Durations_are_shown_as_minutes_or_hours(int seconds, string expected)
    {
        Assert.Equal(expected, DurationFormat.Format(TimeSpan.FromSeconds(seconds)));
    }
}
