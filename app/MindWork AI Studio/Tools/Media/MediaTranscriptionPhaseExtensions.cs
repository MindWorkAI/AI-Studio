using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Media;

/// <summary>
/// Names the phases of a transcription for the user.
/// </summary>
public static class MediaTranscriptionPhaseExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MediaTranscriptionPhaseExtensions).Namespace, nameof(MediaTranscriptionPhaseExtensions));

    /// <param name="phase">The phase of a transcription.</param>
    extension(MediaTranscriptionPhase phase)
    {
        /// <summary>
        /// What AI Studio does in this phase, or an empty text when it does nothing.
        /// </summary>
        public string Name => phase switch
        {
            MediaTranscriptionPhase.QUEUED => TB("Waiting to prepare media"),
            MediaTranscriptionPhase.PROBING => TB("Inspecting media"),
            MediaTranscriptionPhase.TRANSCODING => TB("Preparing audio"),
            MediaTranscriptionPhase.UPLOADING => TB("Transcribing"),
            MediaTranscriptionPhase.CANCELING => TB("Stopping media transcription"),

            _ => string.Empty,
        };
    }
}