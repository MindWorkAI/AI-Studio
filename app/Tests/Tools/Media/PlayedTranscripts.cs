using AIStudio.Settings;
using AIStudio.Tools.Media;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Media;

/// <summary>
/// Finds and stores the transcripts of recordings as the app does, and plays only their transcription.
/// </summary>
/// <param name="settingsManager">The settings, which list the data sources and the transcription providers.</param>
internal sealed class PlayedTranscripts(SettingsManager settingsManager) : FileTranscriptService(new MediaTranscriptionService(null!, settingsManager, null!, [], NullLogger<MediaTranscriptionService>.Instance), settingsManager, NullLogger<FileTranscriptService>.Instance)
{
    private readonly Lock listLock = new();
    private readonly List<string> transcribedRecordings = [];

    /// <summary>
    /// The recordings a provider heard, in order.
    /// </summary>
    public IReadOnlyList<string> TranscribedRecordings
    {
        get
        {
            lock (this.listLock)
                return [..this.transcribedRecordings];
        }
    }

    /// <summary>
    /// Transcribes a recording: gets how to report the progress, and the cancellation token.
    /// </summary>
    public Func<Action<MediaTranscriptionPhase, double?>, CancellationToken, Task<MediaTranscriptionResult>> Transcription { get; set; } = (_, _) => Task.FromResult(MediaTranscriptionResult.Succeeded("Guten Tag ä ß 日本."));

    /// <inheritdoc />
    protected override Task<MediaTranscriptionResult> TranscribeAsync(string recordingPath, TranscriptionProvider provider, Action<MediaTranscriptionPhase, double?> reportProgress, CancellationToken token)
    {
        lock (this.listLock)
            this.transcribedRecordings.Add(recordingPath);

        return this.Transcription(reportProgress, token);
    }
}