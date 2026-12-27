using System.Text.RegularExpressions;

namespace AIStudio.Tools.Media;

/// <summary>
/// The folder below the data directory which holds the transcripts AI Studio keeps for itself.
/// </summary>
/// <remarks>
/// Everybody who keeps transcripts there has a folder of its own in it, since each lets go of them by another rule: a
/// data source has the one named after its id, see DataSourceTranscriptStore, and the Files tools have 'files', see
/// FileTranscriptStore. The transcripts are named alike, '&lt;key&gt;.md', where the key is the SHA-256 hash of the content
/// of the recording.
/// </remarks>
internal static partial class MediaTranscriptFolder
{
    /// <summary>
    /// The name of the folder below the data directory.
    /// </summary>
    public const string NAME = "mediaTranscripts";

    /// <summary>
    /// The name of the folder of the Files tools in it. It is no GUID, so it is never the folder of a data source.
    /// </summary>
    public const string FILES_TOOLS = "files";

    private const string FILE_EXTENSION = ".md";

    /// <summary>
    /// Whether a text is the key of a transcript, i.e. a lowercase SHA-256 hash.
    /// </summary>
    /// <param name="key">The text to check.</param>
    /// <returns>True for a key.</returns>
    public static bool IsKey(string key) => KeyPattern().IsMatch(key);

    /// <summary>
    /// The path of the transcript with the given key.
    /// </summary>
    /// <param name="directory">The folder of the data source or of the Files tools.</param>
    /// <param name="key">The key of the transcript.</param>
    /// <returns>The path, whether or not the transcript exists.</returns>
    /// <exception cref="ArgumentException">The text is no key, so it could lead to another path.</exception>
    public static string GetTranscriptPath(string directory, string key) => IsKey(key)
        ? Path.Join(directory, key + FILE_EXTENSION)
        : throw new ArgumentException("The key of a media transcript has to be a lowercase SHA-256 hash.", nameof(key));

    /// <summary>
    /// Whether a file name is the one of a transcript.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <returns>True for a transcript.</returns>
    public static bool IsTranscript(string fileName) => TranscriptFileNamePattern().IsMatch(fileName);

    /// <summary>
    /// Whether a file name is the one of a temporary file, which an interrupted write leaves behind, see AtomicFile.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <returns>True for a temporary file of a transcript.</returns>
    public static bool IsTemporaryFile(string fileName) => TemporaryFileNamePattern().IsMatch(fileName);

    /// <summary>
    /// The files which AI Studio wrote into the folder of a data source or of the Files tools: transcripts and the
    /// temporary files of interrupted writes. Links are left out.
    /// </summary>
    /// <param name="directoryPath">The folder; it does not have to exist.</param>
    /// <returns>The files.</returns>
    public static IReadOnlyList<FileInfo> ListOwnFiles(string directoryPath)
    {
        var directory = new DirectoryInfo(directoryPath);
        if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return [];

        return directory
            .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true })
            .Where(file => IsTranscript(file.Name) || IsTemporaryFile(file.Name))
            .ToList();
    }

    /// <summary>
    /// Copies the transcripts of all data sources and of the Files tools, e.g. for a backup.
    /// </summary>
    /// <remarks>
    /// Copies only transcripts, file by file and in pieces. Temporary files of an interrupted write,
    /// links, and anything else in the folders stay behind. A copy keeps the time of the last change,
    /// which tells when the Files tools used a transcript last, cf. UnusedFiles.
    /// </remarks>
    /// <param name="dataDirectory">The data directory to copy from.</param>
    /// <param name="targetDirectory">The folder which receives the transcripts below 'mediaTranscripts/', in the same layout.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The number of copied transcripts.</returns>
    public static async Task<int> CopyAllAsync(string dataDirectory, string targetDirectory, CancellationToken token)
    {
        var root = new DirectoryInfo(Path.Join(dataDirectory, NAME));
        if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return 0;

        var copied = 0;
        foreach (var folder in root.EnumerateDirectories("*", new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false }))
        {
            if (folder.Name is not FILES_TOOLS && !Guid.TryParse(folder.Name, out _))
                continue;

            foreach (var file in ListOwnFiles(folder.FullName).Where(file => IsTranscript(file.Name)))
            {
                token.ThrowIfCancellationRequested();

                //
                // The indexing pauses for a backup, but a transcript of the Files tools may go
                // meanwhile, see UnusedFilesCleanupService. Then there is nothing left to copy:
                //
                FileStream source;
                try
                {
                    source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65_536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                }
                catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
                {
                    continue;
                }

                var targetPath = Path.Join(targetDirectory, NAME, folder.Name, file.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                await using (source)
                await using (var target = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65_536, FileOptions.Asynchronous))
                    await source.CopyToAsync(target, token);

                File.SetLastWriteTimeUtc(targetPath, file.LastWriteTimeUtc);
                copied++;
            }
        }

        return copied;
    }

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"^[0-9a-f]{64}\.md$")]
    private static partial Regex TranscriptFileNamePattern();

    [GeneratedRegex(@"^[0-9a-f]{64}\.md\.[0-9a-f]{32}\.tmp$")]
    private static partial Regex TemporaryFileNamePattern();
}