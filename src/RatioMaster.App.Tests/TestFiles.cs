using System.Text;

namespace RatioMaster.App.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rm-app-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

internal static class TestTorrent
{
    public static byte[] Create(string name = "Sample.iso", long length = 100_000, string announce = "http://t.example/announce")
    {
        var info = Encoding.Latin1.GetBytes($"d6:lengthi{length}e4:name{name.Length}:{name}12:piece lengthi16384e6:pieces20:")
            .Concat(new byte[20])
            .Concat("e"u8.ToArray())
            .ToArray();

        return Encoding.Latin1.GetBytes($"d8:announce{announce.Length}:{announce}4:info")
            .Concat(info)
            .Concat("e"u8.ToArray())
            .ToArray();
    }

    public static string Write(TempDirectory directory, string fileName = "sample.torrent", string name = "Sample.iso")
    {
        var path = directory.File(fileName);
        File.WriteAllBytes(path, Create(name));
        return path;
    }
}
