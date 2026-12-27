using AIStudio.Chat;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The calculation results of a chat, whose files lie in the folder of the chat.
/// </summary>
/// <remarks>
/// A chat has no folder before it is stored, which some users decide by hand. A new result therefore waits in the
/// temporary folder of AI Studio, and storing the chat takes it into the folder of the chat, see
/// WorkspaceBehaviour.StoreChatAsync. A result whose chat is never stored goes with the temporary folder.<br/><br/>
///
/// The files follow the references: storing the chat also deletes the files which none of its answers names anymore.
/// Whatever removes an answer, such as deleting it, rolling the chat back, or generating it anew, needs no code of its
/// own for that.
/// </remarks>
/// <param name="chat">The chat.</param>
internal sealed class ChatCalculationResults(ChatThread chat) : ICalculationResultPlace
{
    /// <summary>
    /// The folder of the results in the folder of a chat.
    /// </summary>
    internal const string FOLDER = "dataResults";

    private const string STAGING_FOLDER = "calculation-results";

    /// <inheritdoc />
    public string DirectoryForNewResults => StagingDirectoryOf(chat.ChatId);

    /// <inheritdoc />
    public IReadOnlyList<string> Directories => [this.DirectoryForNewResults, DirectoryIn(WorkspaceBehaviour.GetChatDirectory(chat.WorkspaceId, chat.ChatId))];

    /// <inheritdoc />
    public ulong LastNumber
    {
        get => chat.LastCalculationResultNumber;
        set => chat.LastCalculationResultNumber = value;
    }

    /// <summary>
    /// The place for the results of a chat, or null for a thread which keeps none.
    /// </summary>
    /// <remarks>
    /// Only the chat page has chats with a folder. The thread of an assistant lives in memory, and nobody could refer to
    /// its results later on.
    /// </remarks>
    /// <param name="chat">The thread.</param>
    /// <returns>The place, or null.</returns>
    public static ChatCalculationResults? For(ChatThread chat) => chat.RuntimeComponent is Components.CHAT ? new(chat) : null;

    /// <inheritdoc />
    public IReadOnlyList<StoredCalculationResult> FindResults() => chat.FindCalculationResults();

    /// <summary>
    /// Takes the results which wait in the temporary folder into the folder of the chat.
    /// </summary>
    /// <remarks>
    /// Only those an answer refers to: a file without a reference may belong to a tool call which still runs. A file which
    /// cannot be moved, e.g., since a tool reads it, stays where it is, and the next time the chat is stored tries again.
    /// </remarks>
    /// <param name="chat">The chat.</param>
    /// <param name="chatDirectory">The folder of the chat, which has to exist.</param>
    /// <param name="logger">Hears about files which cannot be moved.</param>
    public static void TakeStagedFiles(ChatThread chat, string chatDirectory, ILogger logger)
    {
        var results = chat.FindCalculationResults();
        if (results.Count is 0)
            return;

        var stagingDirectory = StagingDirectoryOf(chat.ChatId);
        if (!Directory.Exists(stagingDirectory))
            return;

        var directory = DirectoryIn(chatDirectory);
        foreach (var fileName in results.Select(FileNameOf))
        {
            var stagedPath = Path.Join(stagingDirectory, fileName);
            if (!File.Exists(stagedPath))
                continue;

            try
            {
                Directory.CreateDirectory(directory);
                File.Move(stagedPath, Path.Join(directory, fileName), overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "The calculation result '{FileName}' could not be moved into the folder of its chat '{ChatId}'.", fileName, chat.ChatId);
            }
        }
    }

    /// <summary>
    /// Deletes the files of the results which the chat no longer refers to from its folder.
    /// </summary>
    /// <remarks>
    /// Call it only after the chat was written: until then, the chat on the disk may still refer to them. The temporary
    /// folder stays as it is, since a tool call may be about to hand over the reference of a file there.
    /// </remarks>
    /// <param name="chat">The chat, as it was written.</param>
    /// <param name="chatDirectory">The folder of the chat.</param>
    /// <param name="logger">Hears about files which cannot be deleted.</param>
    public static void DeleteFilesWithoutReference(ChatThread chat, string chatDirectory, ILogger logger)
    {
        var directory = DirectoryIn(chatDirectory);
        if (!Directory.Exists(directory))
            return;

        try
        {
            var fileNames = chat.FindCalculationResults().Select(FileNameOf).ToHashSet(StringComparer.Ordinal);
            foreach (var path in Directory.EnumerateFiles(directory))
            {
                if (CalculationResultFile.TryGetNumber(path, out _) && !fileNames.Contains(Path.GetFileName(path)))
                    File.Delete(path);
            }

            if (!Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The calculation results which the chat '{ChatId}' no longer refers to could not be deleted.", chat.ChatId);
        }
    }

    /// <summary>
    /// Copies the files of the results which a copy of a chat still refers to.
    /// </summary>
    /// <remarks>
    /// The results keep their IDs, since the messages of the copy name them. A file which is missing is missing in the copy as well.
    /// </remarks>
    /// <param name="source">The chat which was copied.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="targetChatDirectory">The folder of the copy.</param>
    public static void CopyFiles(ChatThread source, ChatThread copy, string targetChatDirectory)
    {
        var sourceDirectories = new ChatCalculationResults(source).Directories;
        var targetDirectory = DirectoryIn(targetChatDirectory);
        foreach (var fileName in copy.FindCalculationResults().Select(FileNameOf))
        {
            if (sourceDirectories.Select(directory => Path.Join(directory, fileName)).FirstOrDefault(File.Exists) is not { } sourcePath)
                continue;

            Directory.CreateDirectory(targetDirectory);
            File.Copy(sourcePath, Path.Join(targetDirectory, fileName));
        }
    }

    /// <summary>
    /// Deletes the results of a chat which wait in the temporary folder, because the chat is deleted.
    /// </summary>
    /// <param name="chatId">The ID of the chat.</param>
    /// <param name="logger">Hears about files which cannot be deleted.</param>
    public static void DeleteStagedFiles(Guid chatId, ILogger logger)
    {
        var directory = StagingDirectoryOf(chatId);
        if (!Directory.Exists(directory))
            return;

        try
        {
            Directory.Delete(directory, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The calculation results of the deleted chat '{ChatId}' could not be deleted from the temporary folder. The next start of AI Studio tries again.", chatId);
        }
    }

    private static string StagingDirectoryOf(Guid chatId) => Path.Join(TemporaryFiles.GetPathOfDirectory(STAGING_FOLDER), chatId.ToString());

    private static string DirectoryIn(string chatDirectory) => Path.Join(chatDirectory, FOLDER);

    /// <summary>
    /// The name of the file of a result, built from its number, see CalculationResultId.
    /// </summary>
    private static string FileNameOf(StoredCalculationResult result) => CalculationResultId.TryGetNumber(result.Id, out var number)
        ? CalculationResultFile.NameOf(number)
        : throw new ArgumentException("The reference of a calculation result has no valid ID.", nameof(result));
}