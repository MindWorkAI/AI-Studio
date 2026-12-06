namespace Build.Commands;

/// <summary>
/// How mirroring a release to one mirror ended.
/// </summary>
public enum MirrorOutcome
{
    NONE,

    DONE,
    DRY_RUN,
    SKIPPED_NEWER,
    NO_TOKEN,
    FAILED,
}