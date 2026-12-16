namespace RatioMaster.Core.Updates;

public sealed class UpdateChecker(GitHubReleaseClient client)
{
    /// <summary>
    /// Returns the release to offer, or null when the installed version is the newest one.
    /// A user running a pre-release is always offered pre-releases too.
    /// </summary>
    public async Task<ReleaseInfo?> CheckAsync(SemanticVersion current, bool includePreReleases, CancellationToken cancellationToken)
    {
        var latest = await client.GetLatestAsync(includePreReleases || current.IsPreRelease, cancellationToken).ConfigureAwait(false);
        return latest is not null && latest.Version > current ? latest : null;
    }
}
