using System.Text.Json;
using Microsoft.Extensions.Logging;
using RatioMaster.Core.Clients;

namespace RatioMaster.Services;

/// <summary>Loads the client catalog, preferring the user's own clients.json over the embedded one.</summary>
public static class ClientCatalogLoader
{
    public static string DefaultUserFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RatioMaster",
        "clients.json");

    public static ClientCatalog Load(ILogger logger, string? userFilePath = null)
    {
        var path = userFilePath ?? DefaultUserFilePath;
        if (File.Exists(path))
        {
            try
            {
                var catalog = ClientCatalog.LoadFile(path);
                logger.LogInformation("Using the clients defined in {Path}", path);
                return catalog;
            }
            catch (Exception ex) when (ex is JsonException or IOException or ArgumentException or UnauthorizedAccessException)
            {
                logger.LogWarning("Ignoring {Path}, using the built-in clients: {Message}", path, ex.Message);
            }
        }

        return ClientCatalog.LoadDefault();
    }

    /// <summary>Creates the user's clients.json from the built-in catalog when it does not exist yet.</summary>
    public static string EnsureUserFile(string? userFilePath = null)
    {
        var path = userFilePath ?? DefaultUserFilePath;
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, ClientCatalog.ReadEmbeddedJson());
        }

        return path;
    }
}
