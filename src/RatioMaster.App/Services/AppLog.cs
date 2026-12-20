using Microsoft.Extensions.Logging;
using RatioMaster.Core.Updates;

namespace RatioMaster.Services;

/// <summary>Messages of the application, generated at compile time so nothing is formatted when the level is off.</summary>
internal static partial class AppLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "RatioMaster started with {Count} emulated clients")]
    public static partial void Started(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Using the clients defined in {Path}")]
    public static partial void UsingUserClients(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "RatioMaster {Version} is up to date")]
    public static partial void UpToDate(ILogger logger, SemanticVersion version);

    [LoggerMessage(Level = LogLevel.Information, Message = "Version {Version} is available (installed: {Current})")]
    public static partial void UpdateAvailable(ILogger logger, SemanticVersion version, SemanticVersion current);

    [LoggerMessage(Level = LogLevel.Information, Message = "Downloading {Asset} ({Size} bytes)")]
    public static partial void DownloadingUpdate(ILogger logger, string asset, long size);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting the installer from {Folder}")]
    public static partial void StartingInstaller(ILogger logger, string folder);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Could not clear {Folder}: {Message}")]
    public static partial void StagingNotCleared(ILogger logger, string folder, string message);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Name}")]
    public static partial void Removed(ILogger logger, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} torrents")]
    public static partial void RemovedMany(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Name} is already in the list")]
    public static partial void AlreadyInList(ILogger logger, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Added {Name} ({Hash})")]
    public static partial void Added(ILogger logger, string name, string hash);

    [LoggerMessage(Level = LogLevel.Information, Message = "Started again {Count} torrent(s) that were running when RatioMaster closed.")]
    public static partial void Resumed(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Status}")]
    public static partial void IdentityStatus(ILogger logger, string status);
}
