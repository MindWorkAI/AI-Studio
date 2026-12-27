namespace Build.Commands;

/// <summary>
/// The version which a mirror announces as the newest one, before the command changes anything there.
/// </summary>
/// <remarks>
/// A mirror never goes back to an older version: AI Studio would not install it anyway, and a mirror which
/// announces an older version than the others serves nobody. So the command skips a mirror which already announces
/// a newer version than the release, e.g., when a run with --from names an old folder. It runs through when the
/// version is the same, which completes a run which ended halfway.
/// </remarks>
/// <param name="Version">The announced version, or null when the mirror announces none yet.</param>
public sealed record AnnouncedVersion(AppVersion? Version)
{
    /// <summary>
    /// Whether the mirror already announces a newer version than the given one.
    /// </summary>
    /// <param name="version">The version of the release to mirror.</param>
    /// <returns>True, when mirroring the release would take the mirror back to an older version.</returns>
    public bool IsNewerThan(AppVersion version) => this.Version is not null && this.Version.CompareTo(version) > 0;

    /// <summary>
    /// Describes the announced version for the output of the command, e.g., v26.11.1.
    /// </summary>
    public string Description => this.Version?.Tag ?? "no version yet";
}