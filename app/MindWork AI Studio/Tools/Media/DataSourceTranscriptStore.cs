using AIStudio.Settings;

namespace AIStudio.Tools.Media;

/// <summary>
/// Keeps the transcripts of the audio and video files of one data source below the data directory.
/// </summary>
/// <remarks>
/// A data source never writes into the folders of the user: they may be read-only, a network share,
/// or the read-only home folder of the Flatpak, and a transcript which cannot be stored would be paid
/// for again with every run. The transcripts live in 'mediaTranscripts/&lt;data source id&gt;/&lt;key&gt;.md'
/// instead, where the key is the SHA-256 hash of the content of the media file. Renaming or moving a
/// recording, or a sync tool which only touches its write time, finds the transcript again. The path
/// follows from the id and the key, so nothing stores it.
/// </remarks>
/// <param name="dataDirectory">The data directory of AI Studio.</param>
/// <param name="dataSourceId">The id of the data source, a GUID.</param>
internal sealed class DataSourceTranscriptStore(string dataDirectory, string dataSourceId) : IMediaTranscriptLocation
{
    private readonly string directoryPath = Path.Join(dataDirectory, MediaTranscriptFolder.NAME, NormalizeId(dataSourceId));

    /// <summary>
    /// The store of a data source in the data directory of the running app.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>The store.</returns>
    public static DataSourceTranscriptStore ForDataSource(string dataSourceId) => new(SettingsManager.DataDirectory ?? throw new InvalidOperationException("The data directory is not known yet."), dataSourceId);

    /// <summary>
    /// The store of a data source in the data directory of the running app, or null when there is none to clean up.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>The store, or null while the data directory is not known or for an id which is no GUID.</returns>
    public static DataSourceTranscriptStore? TryForDataSource(string dataSourceId) => string.IsNullOrWhiteSpace(SettingsManager.DataDirectory) || !Guid.TryParse(dataSourceId, out _)
        ? null
        : new(SettingsManager.DataDirectory, dataSourceId);

    /// <inheritdoc />
    /// <remarks>
    /// Reads the whole media file to hash it, in pieces. Callers ask only for files which are about
    /// to be read anyway because they are new or changed.
    /// </remarks>
    public async Task<MediaTranscriptSlot> ResolveAsync(string mediaPath, CancellationToken token)
    {
        var key = await FileContentHash.ComputeAsync(mediaPath, token);
        return new(this.GetPath(key), key);
    }

    /// <summary>
    /// This store, for a media file whose content the caller hashed already, so the file is not read twice.
    /// </summary>
    /// <remarks>
    /// Hashing a recording reads all of it, which takes long for a video. The hash counts only while
    /// the file is as it was when it was hashed: the location is asked after its caller took its own
    /// stamp of the file, cf. PersistentMediaTranscript, so a change in between keeps a transcript
    /// out of the place of the content before. Then the file is hashed anew.
    /// </remarks>
    /// <param name="contentHash">The hash of the content, cf. FileContentHash.</param>
    /// <param name="isUnchangedSinceHashed">Whether the file at the given path is still as it was when it was hashed.</param>
    /// <returns>The location.</returns>
    public IMediaTranscriptLocation WithKnownContentHash(string contentHash, Func<string, bool> isUnchangedSinceHashed) => new KnownContentHashLocation(this, contentHash, isUnchangedSinceHashed);

    private sealed class KnownContentHashLocation(DataSourceTranscriptStore store, string contentHash, Func<string, bool> isUnchangedSinceHashed) : IMediaTranscriptLocation
    {
        public Task<MediaTranscriptSlot> ResolveAsync(string mediaPath, CancellationToken token) => isUnchangedSinceHashed(mediaPath)
            ? Task.FromResult(new MediaTranscriptSlot(store.GetPath(contentHash), contentHash))
            : store.ResolveAsync(mediaPath, token);
    }

    /// <summary>
    /// The path of the transcript with the given key.
    /// </summary>
    /// <param name="key">The key of the transcript.</param>
    /// <returns>The path, whether or not the transcript exists.</returns>
    public string GetPath(string key) => MediaTranscriptFolder.GetTranscriptPath(this.directoryPath, key);

    /// <summary>
    /// The keys of all transcripts of this data source.
    /// </summary>
    /// <returns>The keys; empty when the data source has no transcripts.</returns>
    public IReadOnlyList<string> ListKeys()
    {
        return MediaTranscriptFolder.ListOwnFiles(this.directoryPath)
            .Select(file => Path.GetFileName(file.FullName))
            .Where(MediaTranscriptFolder.IsTranscript)
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToList();
    }

    /// <summary>
    /// Deletes the transcript with the given key.
    /// </summary>
    /// <param name="key">The key of the transcript.</param>
    /// <returns>True when a transcript was deleted.</returns>
    public bool Delete(string key)
    {
        var file = new FileInfo(this.GetPath(key));
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return false;

        file.Delete();
        return true;
    }

    /// <summary>
    /// Deletes the temporary files which an interrupted write left behind.
    /// </summary>
    /// <remarks>
    /// Call it only while nothing writes a transcript of this data source, e.g. at the end of a run.
    /// </remarks>
    /// <returns>The number of deleted files.</returns>
    public int DeleteTemporaryFiles()
    {
        var deleted = 0;
        foreach (var file in MediaTranscriptFolder.ListOwnFiles(this.directoryPath).Where(file => MediaTranscriptFolder.IsTemporaryFile(file.Name)))
        {
            file.Delete();
            deleted++;
        }

        return deleted;
    }

    /// <summary>
    /// Deletes every transcript of this data source, together with temporary files a crash left behind.
    /// </summary>
    /// <remarks>
    /// Removes only what this store wrote. Anything else in the folder stays, and the folder with it.
    /// </remarks>
    public void DeleteAll()
    {
        foreach (var file in MediaTranscriptFolder.ListOwnFiles(this.directoryPath))
            file.Delete();

        var directory = new DirectoryInfo(this.directoryPath);
        if (directory.Exists && !directory.Attributes.HasFlag(FileAttributes.ReparsePoint) && !directory.EnumerateFileSystemInfos().Any())
            directory.Delete();
    }

    private static string NormalizeId(string dataSourceId) => Guid.TryParse(dataSourceId, out var id)
        ? id.ToString("D")
        : throw new ArgumentException("The id of a data source with media transcripts has to be a GUID.", nameof(dataSourceId));
}