using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.Media;

/// <summary>
/// Finds the transcripts of the recordings which the Files tools read, and makes the missing ones.
/// </summary>
/// <remarks>
/// An audio or video file holds no text, so its transcript stands for it. This service names the file which holds that
/// transcript, and never its text: whoever wants the text reads the file through the runtime, whose filter against prompt
/// injections then sees it as it sees every other file. The transcripts are stored as the provider wrote them.<br/><br/>
///
/// A transcription takes long and may cost money, so every transcript which AI Studio can find counts, in this order:
/// the one next to the recording, as Batch Processing writes it, then the one in the store of the Files tools, see
/// FileTranscriptStore, and then those of the local data sources which hold the recording, see DataSourceTranscriptStore.
/// Only the tool which the user confirms for it makes a new one.<br/><br/>
///
/// One instance serves every chat at once. Whoever asks for a transcript while it is being made waits for that one, see
/// SharedRequests.
/// </remarks>
public class FileTranscriptService(MediaTranscriptionService transcriptionService, SettingsManager settingsManager, ILogger<FileTranscriptService> logger)
{
    private readonly RecentFileHashes hashes = new();
    private readonly SharedRequests<string, PersistentMediaTranscriptResult> runningTranscriptions = new();

    /// <summary>
    /// Tells everybody who waits for a transcription how far it has got, by the key of the transcript.
    /// </summary>
    private event Action<string, MediaTranscriptionPhase, double?>? ProgressMade;

    /// <summary>
    /// The transcription provider of the app settings, when it may hear a recording which a chat with the given
    /// restrictions works with, see MediaTranscriptionService.GetUsableProvider.
    /// </summary>
    /// <param name="restrictions">What the chat and the recording demand.</param>
    /// <returns>The provider, or null when none is chosen or it may not hear the recording.</returns>
    public TranscriptionProvider? GetUsableProvider(ChatRestrictions restrictions) => transcriptionService.GetUsableProvider(restrictions);

    /// <summary>
    /// Finds the transcript of a recording, without ever making one.
    /// </summary>
    /// <remarks>
    /// Reads the recording once to find it in the stores, which name a transcript by the hash of the content. A transcript
    /// next to the recording goes through the same check as every other file the tools read: one which a link leads out of
    /// the folder, or which the user excluded, does not count.
    /// </remarks>
    /// <param name="recording">The audio or video file.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Where the transcript is, or why there is none: NO_PROVIDER when nobody transcribed the recording yet.</returns>
    internal async Task<PersistentMediaTranscriptResult> FindAsync(FileSearchFile recording, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions, CancellationToken token)
    {
        if (FileSearchRoots.TryResolveFile(roots, recording.DisplayPath + MediaSidecarTranscripts.FILE_SUFFIX, exclusions, out _, out _))
        {
            var besideRecording = await PersistentMediaTranscript.FindAsync(MediaSidecarTranscripts.INSTANCE, recording.FullPath, logger, token);
            if (besideRecording.Status is not PersistentMediaTranscriptStatus.NO_PROVIDER)
                return besideRecording;
        }

        var inStore = await PersistentMediaTranscript.FindAsync(this.CreateStore(), recording.FullPath, logger, token);
        if (inStore.Status is PersistentMediaTranscriptStatus.READY)
            UnusedFiles.MarkAsUsed(inStore.TranscriptPath, DateTimeOffset.UtcNow, logger);

        if (inStore.Status is not PersistentMediaTranscriptStatus.NO_PROVIDER)
            return inStore;

        foreach (var dataSource in LocalFileRequirements.Create(settingsManager.ConfigurationData).DataSourcesOf(recording.FullPath))
        {
            if (DataSourceTranscriptStore.TryForDataSource(dataSource.Id) is not { } dataSourceStore)
                continue;

            var ofDataSource = await PersistentMediaTranscript.FindAsync(new RememberedHashLocation(dataSourceStore, this.hashes), recording.FullPath, logger, token);
            if (ofDataSource.Status is not PersistentMediaTranscriptStatus.NO_PROVIDER)
                return ofDataSource;
        }

        return inStore;
    }

    /// <summary>
    /// Finds the transcript of a recording, or lets the given provider make one and keeps it in the store of the Files tools.
    /// </summary>
    /// <param name="recording">The audio or video file.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <param name="provider">The provider which may hear the recording, or null when none may.</param>
    /// <param name="reportProgress">Receives how far the transcription has got.</param>
    /// <param name="token">Stops waiting. The transcription stops as well, unless somebody else waits for it.</param>
    /// <returns>Where the transcript is, or why there is none.</returns>
    internal async Task<PersistentMediaTranscriptResult> FindOrCreateAsync(FileSearchFile recording, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions, TranscriptionProvider? provider, Action<MediaTranscriptionPhase, double?> reportProgress, CancellationToken token)
    {
        var found = await this.FindAsync(recording, roots, exclusions, token);
        if (found.Status is not PersistentMediaTranscriptStatus.NO_PROVIDER || provider is null)
            return found;

        this.ProgressMade += ReportOwnProgress;
        try
        {
            return await this.runningTranscriptions.RunAsync(found.Key, requestToken => PersistentMediaTranscript.ReadOrCreateAsync(this.CreateStore(), recording.FullPath, provider, (path, checkedProvider, transcriptionToken) => this.TranscribeAsync(path, checkedProvider, (phase, share) => this.ProgressMade?.Invoke(found.Key, phase, share), transcriptionToken), logger, requestToken), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return PersistentMediaTranscriptResult.Cancelled();
        }
        finally
        {
            this.ProgressMade -= ReportOwnProgress;
        }

        void ReportOwnProgress(string key, MediaTranscriptionPhase phase, double? share)
        {
            if (key == found.Key)
                reportProgress(phase, share);
        }
    }

    /// <summary>
    /// Lets a provider transcribe a recording. A test plays this step.
    /// </summary>
    /// <param name="recordingPath">The full path of the audio or video file.</param>
    /// <param name="provider">The provider which may hear it.</param>
    /// <param name="reportProgress">Receives how far the transcription has got.</param>
    /// <param name="token">The cancellation token.</param>
    protected virtual Task<MediaTranscriptionResult> TranscribeAsync(string recordingPath, TranscriptionProvider provider, Action<MediaTranscriptionPhase, double?> reportProgress, CancellationToken token) => transcriptionService.TranscribeAsync(recordingPath, provider, reportProgress, token);

    private FileTranscriptStore CreateStore() => new(SettingsManager.DataDirectory ?? throw new InvalidOperationException("The data directory is not known yet."), this.hashes);

    /// <summary>
    /// The store of a data source, for recordings whose hash this service may know already: a data source hashes a
    /// recording anew every time, which takes long for a video.
    /// </summary>
    private sealed class RememberedHashLocation(DataSourceTranscriptStore store, RecentFileHashes hashes) : IMediaTranscriptLocation
    {
        public async Task<MediaTranscriptSlot> ResolveAsync(string mediaPath, CancellationToken token)
        {
            var key = await hashes.GetAsync(mediaPath, token);
            return new(store.GetPath(key), key);
        }
    }
}