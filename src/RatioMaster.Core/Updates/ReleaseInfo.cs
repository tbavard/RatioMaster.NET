namespace RatioMaster.Core.Updates;

/// <summary>The downloadable file of a release.</summary>
/// <param name="Sha256">Lower-case hex digest published by GitHub for the file, when available.</param>
public sealed record ReleaseAsset(string Name, Uri DownloadUrl, long Size, string? Sha256);

public sealed record ReleaseInfo(
    SemanticVersion Version,
    string Tag,
    bool IsPreRelease,
    string Name,
    string Notes,
    Uri PageUrl,
    ReleaseAsset Asset);

public sealed class UpdateException : Exception
{
    public UpdateException(string message)
        : base(message)
    {
    }

    public UpdateException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
