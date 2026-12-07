namespace Build.Commands;

public static class MirrorOutcomeExtensions
{
    /// <param name="outcome">How mirroring the release to one mirror ended.</param>
    extension(MirrorOutcome outcome)
    {
        /// <summary>
        /// Whether the mirror ended as it should: it serves the release, or a dry run found nothing in the way.
        /// </summary>
        public bool IsSuccess => outcome is MirrorOutcome.DONE or MirrorOutcome.DRY_RUN;

        /// <summary>
        /// Describes the outcome for the summary at the end of the command.
        /// </summary>
        public string Description => outcome switch
        {
            MirrorOutcome.DONE => "serves the release",
            MirrorOutcome.DRY_RUN => "ready, nothing changed in the dry run",
            MirrorOutcome.SKIPPED_NEWER => "skipped, since it already announces a newer version",
            MirrorOutcome.NO_TOKEN => "left out, since there is no token",
            MirrorOutcome.FAILED => "failed, see above",

            _ => "not mirrored",
        };
    }
}