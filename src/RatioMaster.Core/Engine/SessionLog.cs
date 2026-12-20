using Microsoft.Extensions.Logging;

namespace RatioMaster.Core.Engine;

/// <summary>The messages of a session, generated at compile time so nothing is formatted when the level is off.</summary>
internal static partial class SessionLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Announce now ignored: wait {Wait:mm\\:ss} more")]
    public static partial void AnnounceNowIgnored(ILogger logger, TimeSpan wait);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stop condition reached ({Kind}).")]
    public static partial void StopConditionReached(ILogger logger, StopKind kind);

    [LoggerMessage(Level = LogLevel.Information, Message = "Listening for peers on port {Port}.")]
    public static partial void Listening(ILogger logger, int port);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Announce URL: {Url}")]
    public static partial void AnnounceUrl(ILogger logger, Uri url);

    [LoggerMessage(Level = LogLevel.Debug, Message = "New tracker key: {Key}")]
    public static partial void NewKey(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Information, Message = "Next attempt goes to {Host}")]
    public static partial void NextTracker(ILogger logger, string host);

    [LoggerMessage(Level = LogLevel.Information, Message = "No leechers: upload paused.")]
    public static partial void UploadPaused(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Leechers are back: upload resumed.")]
    public static partial void UploadResumed(ILogger logger);

    public static void AnnounceOk(ILogger logger, string label, long uploaded, long downloaded, string swarm, string next)
    {
        if (logger.IsEnabled(LogLevel.Information))
        {
            AnnounceOkMessage(logger, label, ByteSize.Format(uploaded), ByteSize.Format(downloaded), swarm, next);
        }
    }

    public static void NextAttempt(ILogger logger, TimeSpan delay)
    {
        if (logger.IsEnabled(LogLevel.Information))
        {
            NextAttemptMessage(logger, delay.ToString(delay.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss"));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Announce ({Event}) ok · uploaded {Uploaded} · downloaded {Downloaded}{Swarm}{Next}")]
    private static partial void AnnounceOkMessage(ILogger logger, string @event, string uploaded, string downloaded, string swarm, string next);

    [LoggerMessage(Level = LogLevel.Information, Message = "Next attempt in {Delay}")]
    private static partial void NextAttemptMessage(ILogger logger, string delay);
}
