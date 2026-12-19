using System.IO.Compression;
using System.Security.Cryptography;

namespace RatioMaster.Core.Updates;

/// <summary>Downloads a release archive, checks it and extracts it into a work folder.</summary>
public sealed class UpdateDownloader
{
    private const long DefaultMaxExtractedBytes = 2L * 1024 * 1024 * 1024;
    private const string ExecutableName = "RatioMaster.exe";
    private static readonly TimeSpan DefaultStallTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly Func<Uri, bool> _isAllowed;
    private readonly long _maxExtractedBytes;
    private readonly TimeSpan _stallTimeout;

    /// <param name="stallTimeout">The download fails when nothing arrives for this long (30 seconds by default).</param>
    public UpdateDownloader(
        HttpClient http,
        Func<Uri, bool>? isAllowed = null,
        long maxExtractedBytes = DefaultMaxExtractedBytes,
        TimeSpan? stallTimeout = null)
    {
        _http = http;
        _isAllowed = isAllowed ?? IsGitHubUrl;
        _maxExtractedBytes = maxExtractedBytes;
        _stallTimeout = stallTimeout ?? DefaultStallTimeout;
    }

    /// <summary>Only HTTPS addresses served by GitHub are trusted as download sources.</summary>
    public static bool IsGitHubUrl(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        && (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Downloads and checks the archive of <paramref name="release"/>, extracts it under
    /// <paramref name="workDirectory"/> and returns the folder that contains the application.
    /// </summary>
    public async Task<string> PrepareAsync(
        ReleaseInfo release,
        string workDirectory,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var asset = release.Asset;
        if (!_isAllowed(asset.DownloadUrl))
        {
            throw new UpdateException("The download address is not a trusted GitHub address.");
        }

        if (asset.Sha256 is null)
        {
            throw new UpdateException("GitHub published no checksum for this release, so the download cannot be verified.");
        }

        if (asset.Name != Path.GetFileName(asset.Name))
        {
            throw new UpdateException("The archive name is not valid.");
        }

        Directory.CreateDirectory(workDirectory);
        var archivePath = Path.Combine(workDirectory, asset.Name);
        var extractDirectory = Path.Combine(workDirectory, "extracted");

        await DownloadAsync(asset, archivePath, progress, cancellationToken).ConfigureAwait(false);

        try
        {
            if (Directory.Exists(extractDirectory))
            {
                Directory.Delete(extractDirectory, recursive: true);
            }

            Extract(archivePath, extractDirectory);
            return FindApplicationFolder(extractDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new UpdateException("The update could not be unpacked: " + ex.Message, ex);
        }
        finally
        {
            DeleteQuietly(archivePath);
        }
    }

    private void Extract(string archivePath, string destination)
    {
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;

        try
        {
            using var archive = ZipFile.OpenRead(archivePath);
            if (archive.Entries.Sum(entry => entry.Length) > _maxExtractedBytes)
            {
                throw new UpdateException("The archive is unexpectedly large.");
            }

            long written = 0;

            foreach (var entry in archive.Entries)
            {
                var target = Path.GetFullPath(Path.Combine(destination, entry.FullName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new UpdateException("The archive contains an unsafe path.");
                }

                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.Open();
                using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
                var buffer = new byte[81920];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    written += read;
                    if (written > _maxExtractedBytes)
                    {
                        throw new UpdateException("The archive is unexpectedly large.");
                    }

                    output.Write(buffer, 0, read);
                }
            }
        }
        catch (InvalidDataException ex)
        {
            throw new UpdateException("The downloaded archive is damaged.", ex);
        }
    }

    private static string FindApplicationFolder(string extractDirectory)
    {
        if (File.Exists(Path.Combine(extractDirectory, ExecutableName)))
        {
            return extractDirectory;
        }

        var candidates = Directory.GetDirectories(extractDirectory)
            .Where(directory => File.Exists(Path.Combine(directory, ExecutableName)))
            .ToList();

        return candidates.Count == 1
            ? candidates[0]
            : throw new UpdateException($"The archive does not contain {ExecutableName}.");
    }

    private async Task DownloadAsync(ReleaseAsset asset, string archivePath, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        try
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stall.CancelAfter(_stallTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, asset.DownloadUrl);
            request.Headers.UserAgent.Add(new System.Net.Http.Headers.ProductInfoHeaderValue("RatioMaster-Updater", "1.0"));
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token)
                .ConfigureAwait(false);

            if (response.RequestMessage?.RequestUri is { } finalUrl && !_isAllowed(finalUrl))
            {
                throw new UpdateException("The download was redirected to an address that is not trusted.");
            }

            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? asset.Size;

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long received = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false))
            await using (var file = new FileStream(archivePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
                {
                    stall.CancelAfter(_stallTimeout);
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    received += read;
                    if (total > 0)
                    {
                        progress?.Report(Math.Min(1.0, (double)received / total));
                    }
                }
            }

            if (asset.Size > 0 && received != asset.Size)
            {
                throw new UpdateException("The download is incomplete.");
            }

            if (asset.Sha256 is not null && !Convert.ToHexStringLower(hash.GetHashAndReset()).Equals(asset.Sha256, StringComparison.Ordinal))
            {
                throw new UpdateException("The downloaded file does not match the checksum published by GitHub.");
            }

            progress?.Report(1.0);
        }
        catch (HttpRequestException ex)
        {
            DeleteQuietly(archivePath);
            throw new UpdateException("The download failed: " + ex.Message, ex);
        }
        catch (IOException ex)
        {
            DeleteQuietly(archivePath);
            throw new UpdateException("The archive could not be saved: " + ex.Message, ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            DeleteQuietly(archivePath);
            throw new UpdateException($"The download stalled: nothing arrived for {_stallTimeout.TotalSeconds:0} seconds.", ex);
        }
        catch
        {
            DeleteQuietly(archivePath);
            throw;
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
