using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace RatioMaster.Core.Tests.Support;

internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    private readonly List<HttpRequestMessage> _requests = [];

    public IReadOnlyList<HttpRequestMessage> Requests => _requests;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Add(request);
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Bytes(byte[] data, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(data) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        return response;
    }
}

internal static class ReleaseJson
{
    public const string AssetUrl = "https://github.com/tbavard/RatioMaster.NET/releases/download/{0}/RatioMaster-{1}-win-x64.zip";

    public static string Asset(string version, long size = 1000, string? digest = null, string? name = null, string? tag = null)
    {
        var url = string.Format(AssetUrl, tag ?? "v" + version, version);
        var digestPart = digest is null ? string.Empty : $",\"digest\":\"{digest}\"";
        return $$"""{"name":"{{name ?? $"RatioMaster-{version}-win-x64.zip"}}","size":{{size}},"browser_download_url":"{{url}}"{{digestPart}}}""";
    }

    public static string Release(
        string tag,
        bool prerelease = false,
        bool draft = false,
        string? assets = null,
        string body = "Notes",
        string? name = null)
    {
        var version = tag.TrimStart('v');
        return $$"""
            {"tag_name":"{{tag}}","name":"{{name ?? "RatioMaster " + version}}","draft":{{draft.ToString().ToLowerInvariant()}},
             "prerelease":{{prerelease.ToString().ToLowerInvariant()}},"body":"{{body}}",
             "html_url":"https://github.com/tbavard/RatioMaster.NET/releases/tag/{{tag}}","assets":[{{assets ?? Asset(version)}}]}
            """;
    }

    public static string List(params string[] releases) => "[" + string.Join(",", releases) + "]";
}

internal static class ZipBuilder
{
    public static byte[] Create(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    public static byte[] ValidApplication() => Create(
        ("RatioMaster/RatioMaster.exe", "exe"),
        ("RatioMaster/Assets/Main.ico", "ico"),
        ("RatioMaster/RatioMaster.dll", "dll"));
}
