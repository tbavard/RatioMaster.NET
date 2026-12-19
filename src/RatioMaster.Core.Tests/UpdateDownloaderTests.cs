using System.Net;
using System.Security.Cryptography;
using RatioMaster.Core.Tests.Support;
using RatioMaster.Core.Updates;

namespace RatioMaster.Core.Tests;

public sealed class UpdateDownloaderTests : IDisposable
{
    private readonly string _work = Path.Combine(Path.GetTempPath(), "rm-core-update-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_work, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static ReleaseInfo Release(byte[] archive, bool withDigest = true, string host = "github.com", long? size = null)
    {
        var digest = withDigest ? Convert.ToHexStringLower(SHA256.HashData(archive)) : null;
        var asset = new ReleaseAsset(
            "RatioMaster-9.0.0-win-x64.zip",
            new Uri($"https://{host}/tbavard/RatioMaster.NET/releases/download/v9.0.0/RatioMaster-9.0.0-win-x64.zip"),
            size ?? archive.Length,
            digest);
        return new ReleaseInfo(SemanticVersion.Parse("9.0.0"), "v9.0.0", false, "9.0.0", string.Empty, new Uri("https://github.com/x"), asset);
    }

    private static UpdateDownloader Create(Func<HttpRequestMessage, HttpResponseMessage> respond, Func<Uri, bool>? allowed = null) =>
        new(new HttpClient(new StubHandler(respond)), allowed);

    [Fact]
    public async Task Downloads_checks_and_extracts_the_application()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = Create(_ => StubHandler.Bytes(archive));

        var folder = await downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(folder, "RatioMaster.exe")));
        Assert.True(File.Exists(Path.Combine(folder, "Assets", "Main.ico")));
        Assert.Equal("RatioMaster", Path.GetFileName(folder));
        Assert.Empty(Directory.GetFiles(_work, "*.zip"));
    }

    [Fact]
    public async Task Finds_the_package_of_the_launcher_layout()
    {
        var archive = ZipBuilder.Create(
            ("RatioMaster/RatioMaster.exe", "launcher"),
            ("RatioMaster/app/RatioMaster.exe", "exe"),
            ("RatioMaster/app/RatioMaster.dll", "dll"));
        var downloader = Create(_ => StubHandler.Bytes(archive));

        var folder = await downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None);

        Assert.Equal("RatioMaster", Path.GetFileName(folder));
        Assert.True(File.Exists(Path.Combine(folder, "app", "RatioMaster.dll")));
    }

    [Fact]
    public async Task A_download_that_stops_receiving_fails_instead_of_hanging()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = new UpdateDownloader(
            new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream(archive[..10])) })),
            stallTimeout: TimeSpan.FromMilliseconds(200));

        var error = await Assert.ThrowsAsync<UpdateException>(() => downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("stalled", error.Message);
        Assert.Empty(Directory.GetFiles(_work, "*.zip"));
    }

    [Fact]
    public async Task A_cancelled_download_is_reported_as_cancelled()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = Create(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream(archive[..10])) });
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => downloader.PrepareAsync(Release(archive), _work, null, cancel.Token));
    }

    /// <summary>Unlike Progress&lt;T&gt;, which posts each value to the thread pool, records it at once: no wait is needed.</summary>
    private sealed class ImmediateProgress(List<double> values) : IProgress<double>
    {
        public void Report(double value)
        {
            lock (values)
            {
                values.Add(value);
            }
        }
    }

    /// <summary>Sends a few bytes, then nothing, like a connection that died without closing.</summary>
    private sealed class StallingStream(byte[] start) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position < start.Length)
            {
                var count = Math.Min(buffer.Length, start.Length - _position);
                start.AsMemory(_position, count).CopyTo(buffer);
                _position += count;
                return count;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Identifies_itself_in_the_download_request()
    {
        var archive = ZipBuilder.ValidApplication();
        HttpRequestMessage? seen = null;
        var downloader = Create(request =>
        {
            seen = request;
            return StubHandler.Bytes(archive);
        });

        await downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None);

        Assert.Contains("RatioMaster-Updater", seen!.Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task Accepts_an_archive_without_a_root_folder()
    {
        var archive = ZipBuilder.Create(("RatioMaster.exe", "exe"), ("RatioMaster.dll", "dll"));
        var downloader = Create(_ => StubHandler.Bytes(archive));

        var folder = await downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(folder, "RatioMaster.exe")));
    }

    [Fact]
    public async Task Reports_progress_up_to_completion()
    {
        var archive = ZipBuilder.ValidApplication();
        var values = new List<double>();
        var downloader = Create(_ => StubHandler.Bytes(archive));

        await downloader.PrepareAsync(Release(archive), _work, new ImmediateProgress(values), CancellationToken.None);

        Assert.NotEmpty(values);
        Assert.Equal(1.0, values.Max());
        Assert.All(values, value => Assert.InRange(value, 0.0, 1.0));
    }

    [Fact]
    public async Task Rejects_a_file_that_does_not_match_the_published_checksum()
    {
        var archive = ZipBuilder.ValidApplication();
        var tampered = ZipBuilder.Create(("RatioMaster/RatioMaster.exe", "malware"));
        var downloader = Create(_ => StubHandler.Bytes(tampered));

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive, size: tampered.Length), _work, null, CancellationToken.None));

        Assert.Contains("checksum", error.Message);
        Assert.Empty(Directory.GetFiles(_work));
    }

    [Fact]
    public async Task Rejects_an_incomplete_download()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = Create(_ => StubHandler.Bytes(archive[..(archive.Length / 2)]));

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("incomplete", error.Message);
        Assert.Empty(Directory.GetFiles(_work));
    }

    [Fact]
    public async Task Refuses_a_release_without_a_published_checksum_before_downloading_anything()
    {
        var archive = ZipBuilder.ValidApplication();
        var requests = 0;
        var downloader = Create(_ =>
        {
            requests++;
            return StubHandler.Bytes(archive);
        });

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive, withDigest: false), _work, null, CancellationToken.None));

        Assert.Contains("checksum", error.Message);
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task Refuses_an_archive_that_unpacks_to_more_than_the_limit()
    {
        var archive = ZipBuilder.Create(("RatioMaster/RatioMaster.exe", new string('a', 5000)));
        var downloader = new UpdateDownloader(new HttpClient(new StubHandler(_ => StubHandler.Bytes(archive))), maxExtractedBytes: 1000);

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("large", error.Message);
        Assert.Empty(Directory.GetFiles(_work, "*.zip"));
    }

    [Fact]
    public async Task A_disk_problem_while_unpacking_is_an_update_error_and_leaves_no_archive()
    {
        var archive = ZipBuilder.ValidApplication();
        Directory.CreateDirectory(_work);
        File.WriteAllText(Path.Combine(_work, "extracted"), "a file where the folder should go");
        var downloader = Create(_ => StubHandler.Bytes(archive));

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("unpacked", error.Message);
        Assert.Empty(Directory.GetFiles(_work, "*.zip"));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("RatioMaster/../../evil.txt")]
    [InlineData("..\\evil.txt")]
    public async Task Refuses_archives_that_write_outside_the_work_folder(string entryName)
    {
        var archive = ZipBuilder.Create(("RatioMaster/RatioMaster.exe", "exe"), (entryName, "evil"));
        var downloader = Create(_ => StubHandler.Bytes(archive));

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("unsafe", error.Message);
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_work)!, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(_work, "evil.txt")));
    }

    [Fact]
    public async Task Refuses_an_archive_without_the_executable()
    {
        var archive = ZipBuilder.Create(("RatioMaster/readme.txt", "hello"));
        var downloader = Create(_ => StubHandler.Bytes(archive));

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("RatioMaster.exe", error.Message);
    }

    [Fact]
    public async Task Refuses_a_damaged_archive()
    {
        var garbage = new byte[2000];
        new Random(3).NextBytes(garbage);
        var downloader = Create(_ => StubHandler.Bytes(garbage));

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(garbage), _work, null, CancellationToken.None));

        Assert.Contains("damaged", error.Message);
    }

    [Theory]
    [InlineData("example.com")]
    [InlineData("github.com.evil.example")]
    [InlineData("notgithub.com")]
    public async Task Refuses_untrusted_download_addresses_without_any_request(string host)
    {
        var archive = ZipBuilder.ValidApplication();
        var requests = 0;
        var downloader = Create(_ =>
        {
            requests++;
            return StubHandler.Bytes(archive);
        });

        await Assert.ThrowsAsync<UpdateException>(() => downloader.PrepareAsync(Release(archive, host: host), _work, null, CancellationToken.None));

        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task Refuses_plain_http()
    {
        var archive = ZipBuilder.ValidApplication();
        var release = Release(archive) with
        {
            Asset = Release(archive).Asset with { DownloadUrl = new Uri("http://github.com/x/RatioMaster-9.0.0-win-x64.zip") },
        };

        await Assert.ThrowsAsync<UpdateException>(() =>
            Create(_ => StubHandler.Bytes(archive)).PrepareAsync(release, _work, null, CancellationToken.None));
    }

    [Fact]
    public async Task Refuses_a_redirect_to_an_untrusted_host()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = Create(_ =>
        {
            var response = StubHandler.Bytes(archive);
            response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.example/payload.zip");
            return response;
        });

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("redirected", error.Message);
    }

    [Fact]
    public async Task Follows_a_redirect_to_githubs_content_servers()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = Create(_ =>
        {
            var response = StubHandler.Bytes(archive);
            response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://release-assets.githubusercontent.com/abc");
            return response;
        });

        var folder = await downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(folder, "RatioMaster.exe")));
    }

    [Fact]
    public async Task Reports_http_errors()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = Create(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var error = await Assert.ThrowsAsync<UpdateException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None));

        Assert.Contains("failed", error.Message);
    }

    [Fact]
    public async Task Can_be_cancelled()
    {
        var archive = ZipBuilder.ValidApplication();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var downloader = Create(_ => StubHandler.Bytes(archive));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            downloader.PrepareAsync(Release(archive), _work, null, cts.Token));
    }

    [Fact]
    public async Task Replaces_a_previous_extraction()
    {
        var archive = ZipBuilder.ValidApplication();
        var downloader = Create(_ => StubHandler.Bytes(archive));
        var stale = Path.Combine(_work, "extracted", "RatioMaster", "old-file.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        File.WriteAllText(stale, "old");

        var folder = await downloader.PrepareAsync(Release(archive), _work, null, CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(folder, "old-file.dll")));
    }

    [Theory]
    [InlineData("https://github.com/a/b/releases/download/v1/x.zip", true)]
    [InlineData("https://objects.githubusercontent.com/x", true)]
    [InlineData("https://release-assets.githubusercontent.com/x", true)]
    [InlineData("http://github.com/a/b", false)]
    [InlineData("https://githubusercontent.com.evil.example/x", false)]
    [InlineData("https://evilgithub.com/x", false)]
    public void Trusts_only_github_https_addresses(string url, bool expected)
    {
        Assert.Equal(expected, UpdateDownloader.IsGitHubUrl(new Uri(url)));
    }
}
