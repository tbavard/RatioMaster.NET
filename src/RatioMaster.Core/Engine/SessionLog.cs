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

    [LoggerMessage(Level = LogLevel.Information, Message = "Announce ({Event}) ok · uploaded {Uploaded} · downloaded {Downloaded}{Swarm}{Next}")]
    public static partial void AnnounceOk(ILogger logger, string @event, LoggedBytes uploaded, LoggedBytes downloaded, string swarm, string next);

    [LoggerMessage(Level = LogLevel.Information, Message = "Next attempt in {Delay}")]
    public static partial void NextAttempt(ILogger logger, LoggedDelay delay);
}

/// <summary>A byte count that is only formatted when the message is written.</summary>
internal readonly struct LoggedBytes(long value)
{
    public override string ToString() => ByteSize.Format(value);
}

/// <summary>A delay that is only formatted when the message is written.</summary>
internal readonly struct LoggedDelay(TimeSpan value)
{
    public override string ToString() => value.ToString(value.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
}
