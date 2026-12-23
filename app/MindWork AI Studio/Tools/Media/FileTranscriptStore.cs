namespace AIStudio.Tools.Media;

/// <summary>
/// Keeps the transcripts of the audio and video files which the Files tools transcribed for an AI, one file for each.
/// </summary>
/// <remarks>
/// The transcripts live in 'mediaTranscripts/files/&lt;key&gt;.md' below the data directory, next to those of the data
/// sources, see MediaTranscriptFolder. The key is the SHA-256 hash of the content of the recording: the tools never write
/// into the folders of the user, and a recording which somebody renamed or moved finds its transcript again. Every chat
/// shares them. A transcript costs money, so a backup takes it along, and it stays until nobody used it for UNUSED_DAYS days,
/// see UnusedFilesCleanupService. FileTranscriptService notes each use.<br/><br/>
///
/// The files hold what the transcription provider wrote before the filter against prompt injections saw it. The runtime
/// filters them with every use, as every other file: an improved filter then covers older transcripts as well.
/// </remarks>
/// <param name="dataDirectory">The data directory of AI Studio.</param>
/// <param name="hashes">The hashes of the recordings used last.</param>
internal sealed class FileTranscriptStore(string dataDirectory, RecentFileHashes hashes) : IMediaTranscriptLocation
{
    /// <summary>
    /// After how many days without use a transcript goes.
    /// </summary>
    public const int UNUSED_DAYS = 30;

    /// <summary>
    /// The folder of the transcripts in a data directory.
    /// </summary>
    /// <param name="dataDirectory">The data directory of AI Studio.</param>
    /// <returns>The path of the folder, whether or not it exists.</returns>
    public static string DirectoryIn(string dataDirectory) => Path.Join(dataDirectory, MediaTranscriptFolder.NAME, MediaTranscriptFolder.FILES_TOOLS);

    /// <inheritdoc />
    public async Task<MediaTranscriptSlot> ResolveAsync(string mediaPath, CancellationToken token)
    {
        var key = await hashes.GetAsync(mediaPath, token);
        return new(this.GetPath(key), key);
    }

    /// <summary>
    /// The path of the transcript with the given key.
    /// </summary>
    /// <param name="key">The hash of the content of the recording, see FileContentHash.</param>
    /// <returns>The path, whether or not the transcript exists.</returns>
    public string GetPath(string key) => MediaTranscriptFolder.GetTranscriptPath(DirectoryIn(dataDirectory), key);
}