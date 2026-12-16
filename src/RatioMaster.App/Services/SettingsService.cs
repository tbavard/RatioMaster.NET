using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RatioMaster.Models;

namespace RatioMaster.Services;

public interface ISettingsService
{
    AppSettings Current { get; }

    event Action? Changed;

    void Save();
}

public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly ILogger<SettingsService> _logger;

    public SettingsService(ILogger<SettingsService> logger, string? path = null, string? legacyPath = null)
    {
        _logger = logger;
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RatioMaster",
            "settings.json");

        if (File.Exists(_path))
        {
            Current = Load();
            return;
        }

        var imported = LegacySettingsImporter.TryLoad(legacyPath ?? LegacySettingsImporter.DefaultPath);
        Current = imported ?? new AppSettings();
        if (imported is not null)
        {
            _logger.LogInformation("Imported the settings of the previous version");
            Save();
        }
    }

    public AppSettings Current { get; }

    public event Action? Changed;

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Current, JsonOptions));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            _logger.LogWarning(ex, "Could not save settings to {Path}", _path);
        }

        Changed?.Invoke();
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonOptions) ?? new AppSettings();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            var kept = ex is JsonException ? CorruptFile.MoveAside(_path) : null;
            _logger.LogWarning(ex, "Could not read settings from {Path}, using defaults. Unreadable file kept as {Kept}", _path, kept ?? "(not kept)");
        }

        return new AppSettings();
    }
}
