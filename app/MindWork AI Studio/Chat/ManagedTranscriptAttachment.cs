using System.Text;

namespace AIStudio.Chat;

/// <summary>
/// The transcript of a media file, made by the media feature and kept by its chat.
/// </summary>
/// <param name="FileName">Display file name.</param>
/// <param name="FilePath">Absolute staged or chat-owned path.</param>
/// <param name="FileSizeBytes">Current file size.</param>
/// <param name="OriginalFileName">Original media file name used in the title and stem.</param>
/// <param name="IsStaged">Whether the file still lives in operation staging.</param>
public sealed record ManagedTranscriptAttachment(string FileName, string FilePath, long FileSizeBytes, string OriginalFileName, bool IsStaged)
    : ManagedAttachment(FileName, FilePath, FileSizeBytes)
{
    /// <summary>The folder within the attachments folder which holds the transcripts.</summary>
    internal const string TRANSCRIPTS_FOLDER = "transcripts";

    /// <inheritdoc />
    protected override string KindFolder => TRANSCRIPTS_FOLDER;

    /// <summary>Gets the directory which holds the transcripts of a chat.</summary>
    /// <param name="chatDirectory">The directory of the chat.</param>
    /// <returns>The transcript directory, which may not exist yet.</returns>
    public static string GetTranscriptDirectory(string chatDirectory) => GetDirectory(chatDirectory, TRANSCRIPTS_FOLDER);

    /// <summary>Refreshes the path-derived name and current file size.</summary>
    public override ManagedAttachment Normalize()
    {
        var size = File.Exists(this.FilePath) ? new FileInfo(this.FilePath).Length : 0;
        return this with { FileName = Path.GetFileName(this.FilePath), FileSizeBytes = size };
    }

    /// <inheritdoc />
    public override ManagedAttachment WithFilePath(string filePath) => new ManagedTranscriptAttachment(this.FileName, filePath, this.FileSizeBytes, this.OriginalFileName, this.IsStaged) { ProvenanceId = this.ProvenanceId, Version = this.Version };

    /// <summary>Creates a transcript in an operation-specific folder of the temporary folder of AI Studio, see TemporaryFiles.</summary>
    /// <param name="originalPath">Original media path.</param>
    /// <param name="transcript">Provider transcript.</param>
    /// <returns>The staged managed attachment.</returns>
    public static async Task<ManagedTranscriptAttachment> CreateStagedAsync(string originalPath, string transcript)
    {
        var originalFileName = Path.GetFileName(originalPath);
        var stagingPath = CreateStagingPath();
        await File.WriteAllTextAsync(stagingPath, BuildMarkdown(originalFileName, transcript), new UTF8Encoding(false));
        return FromPath(stagingPath, originalFileName, isStaged: true);
    }

    /// <summary>
    /// Moves the file of a transcript which a chat owns back into the staging area, e.g., because the chat leaves the disk while it lives on in memory.
    /// </summary>
    /// <remarks>
    /// Storing the chat again takes the transcript into its directory, as it does with every transcript
    /// which was made before the chat was stored. The transcript keeps the entry of the text it was sent
    /// with, since it is still the same transcript of the same chat.
    /// </remarks>
    /// <param name="transcript">The transcript in the directory of its chat.</param>
    /// <returns>The staged transcript.</returns>
    public static ManagedTranscriptAttachment StageAgain(ManagedTranscriptAttachment transcript)
    {
        var stagingPath = CreateStagingPath();
        File.Move(transcript.FilePath, stagingPath);
        return FromPath(stagingPath, transcript.OriginalFileName, isStaged: true) with { ProvenanceId = transcript.ProvenanceId, Version = transcript.Version };
    }

    /// <summary>Creates an operation-specific folder in the temporary folder of AI Studio, see TemporaryFiles, and returns the path of a new transcript file inside.</summary>
    private static string CreateStagingPath() => Path.Combine(TemporaryFiles.CreateDirectory(), $"{Guid.NewGuid():N}.md");

    /// <summary>Writes transcript Markdown to a temporary file and atomically publishes it.</summary>
    /// <param name="targetPath">Final managed target path.</param>
    /// <param name="originalFileName">Original media file name.</param>
    /// <param name="transcript">Provider transcript.</param>
    /// <returns>The chat-owned managed attachment.</returns>
    internal static async Task<ManagedTranscriptAttachment> CreateAtomicAsync(string targetPath, string originalFileName, string transcript)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        await AtomicFile.WriteTextAsync(targetPath, BuildMarkdown(originalFileName, transcript), new UTF8Encoding(false), CancellationToken.None, overwrite: false);
        return FromPath(targetPath, originalFileName, isStaged: false);
    }

    /// <summary>Normalizes the stem of an original media file name for the name of its transcript.</summary>
    /// <param name="originalFileName">Original media file name.</param>
    /// <returns>A non-empty stem containing at most 80 Unicode text characters.</returns>
    internal static string NormalizeOriginalStem(string originalFileName) => NormalizeStem(Path.GetFileNameWithoutExtension(originalFileName), "media");

    /// <summary>Creates an attachment record from a file already written to disk.</summary>
    private static ManagedTranscriptAttachment FromPath(string path, string originalFileName, bool isStaged) => new(
        Path.GetFileName(path),
        path,
        new FileInfo(path).Length,
        originalFileName,
        isStaged);

    /// <summary>Builds the Markdown of a transcript; both callers write it without a UTF-8 byte-order mark.</summary>
    private static string BuildMarkdown(string originalFileName, string transcript) =>
        $"""
         # Transcription: {originalFileName}

         {transcript.Trim()}
         """;
}