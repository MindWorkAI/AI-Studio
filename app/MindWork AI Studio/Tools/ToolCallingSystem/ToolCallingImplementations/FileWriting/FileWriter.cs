using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Writes one file for a tool, and nothing beyond what the user confirmed.
/// </summary>
/// <remarks>
/// Between the confirmation and the call, the computer goes on: another call or another program may create the file, change
/// it, or turn a folder on the way to it into a link. So the writer takes the lock of the file, looks at everything once
/// more, and refuses when the call would now do more than the user saw. The file is complete or stays as it was, see
/// AtomicFile, and a call which fails takes the folders along which it created.
/// </remarks>
internal static class FileWriter
{
    private const int BUFFER_SIZE = 64 * 1024;

    /// <summary>
    /// Writes a file whose content came about elsewhere first, see StagedDocument.
    /// </summary>
    /// <remarks>
    /// How large an Office document or a stored result becomes shows only once it is complete.
    /// </remarks>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="target">The file, see FileWritingAccess.ResolveTarget.</param>
    /// <param name="mode">What to do when it exists.</param>
    /// <param name="confirmedRequirement">What the user confirmed, see ToolExecutionContext.ConfirmedRequirement.</param>
    /// <param name="contentPath">The path of the file which holds the complete content.</param>
    /// <param name="logger">Where the errors of the system go, which hold full paths.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ToolExecutionBlockedException">The file was not written, see FileWritingErrorCodes.</exception>
    public static Task<FileWriteOutcome> WriteAsync(FileWritingAccess access, FileWriteTarget target, FileWriteMode mode, ToolApprovalRequirement confirmedRequirement, string contentPath, ILogger logger, CancellationToken token) =>
        WriteAsync(access, target, mode, confirmedRequirement, new FileInfo(contentPath).Length, async (_, stream, writeToken) =>
        {
            await using var file = new FileStream(contentPath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await file.CopyToAsync(stream, BUFFER_SIZE, writeToken);
        }, logger, token);

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="target">The file, see FileWritingAccess.ResolveTarget.</param>
    /// <param name="mode">What to do when it exists.</param>
    /// <param name="confirmedRequirement">What the user confirmed, see ToolExecutionContext.ConfirmedRequirement.</param>
    /// <param name="bytes">How many bytes the call adds to the file, or puts in place of its content.</param>
    /// <param name="write">Writes the whole new content of the file, for APPEND including the one it has.</param>
    /// <param name="logger">Where the errors of the system go, which hold full paths.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ToolExecutionBlockedException">The file was not written, see FileWritingErrorCodes.</exception>
    public static async Task<FileWriteOutcome> WriteAsync(FileWritingAccess access, FileWriteTarget target, FileWriteMode mode, ToolApprovalRequirement confirmedRequirement, long bytes, Func<FileWritePlan, Stream, CancellationToken, Task> write, ILogger logger, CancellationToken token)
    {
        using var fileLock = FileWriteLocks.TryAcquire(target.PhysicalPath) ?? throw FileWritingRefusals.Busy(target);
        if (!string.Equals(access.ResolveTarget(target.DisplayPath).PhysicalPath, target.PhysicalPath, PathTools.COMPARISON))
            throw FileWritingRefusals.NotConfirmed(target);

        var plan = access.Plan(target, mode, bytes);
        if (ToolApprovalRules.StricterOf(confirmedRequirement, plan.Requirement) != confirmedRequirement)
            throw FileWritingRefusals.NotConfirmed(target);

        var scope = access.ChatThread.RuntimeFileWriteScope;
        if (scope is not null && !scope.TryReserve(bytes))
            throw FileWritingRefusals.BudgetExceeded(target);

        var createdFolders = new List<string>();
        try
        {
            // Replacing a file by a rename needs no right to write the file itself, so nothing else would protect it:
            if (plan.Action is not FileWriteAction.CREATE && File.GetAttributes(target.PhysicalPath).HasFlag(FileAttributes.ReadOnly))
                throw FileWritingRefusals.NotWritable(target, access.LinuxPackageType);

            if (access.WouldLoseFilesIn(Path.GetDirectoryName(target.PhysicalPath)!))
                throw FileWritingRefusals.NotWritable(target, access.LinuxPackageType);

            CreateFolders(Path.GetDirectoryName(target.PhysicalPath), createdFolders);

            // The user can get back what the AI wrote, but not what the call replaces:
            await AtomicFile.WriteAsync(target.PhysicalPath, async (stream, writeToken) =>
            {
                if (plan.Action is not FileWriteAction.CREATE)
                    KeepRights(target.PhysicalPath, stream);

                await write(plan, stream, writeToken);
            }, token, overwrite: plan.Action is not FileWriteAction.CREATE, flushToDisk: plan.Action is not FileWriteAction.CREATE, logger);
        }
        catch (Exception exception)
        {
            scope?.Release(bytes);
            RemoveEmptyFolders(createdFolders);
            if (exception is not (IOException or UnauthorizedAccessException))
                throw;

            // Another program created the file while this call wrote its own:
            if (plan.Action is FileWriteAction.CREATE && target.Exists)
                throw FileWritingRefusals.NotConfirmed(target);

            logger.LogWarning(exception, "Could not write the file '{FilePath}' for the AI.", target.PhysicalPath);
            throw FileWritingRefusals.NotWritable(target, access.LinuxPackageType);
        }

        // Whoever adds to a file knows as much of it as before; anything else leaves only what the AI wrote:
        var knownParts = plan.Action is FileWriteAction.APPEND ? plan.KnownParts : [KnownFilePart.WHOLE_FILE];
        IReadOnlyList<KnownFileContent> knownContents = knownParts.Count > 0 && FileState.Read(target.PhysicalPath) is { } state ? [new(state, knownParts)] : [];
        var file = new FileInfo(target.PhysicalPath);
        return new(plan, new WrittenFile
        {
            Path = target.FullPath,
            SizeBytes = file.Exists ? file.Length : plan.PreviousBytes + bytes,
            LastWriteUtc = file.LastWriteTimeUtc,
            IsByAIAlone = plan.IsByAIAlone,
        }, knownContents);
    }

    /// <summary>
    /// Gives the new file the rights of the one it replaces, so that a private file stays private and a script stays executable.
    /// </summary>
    /// <remarks>
    /// On Windows, a file takes its rights from its folder.
    /// </remarks>
    private static void KeepRights(string path, Stream stream)
    {
        if (OperatingSystem.IsWindows() || stream is not FileStream fileStream)
            return;

        var rights = File.GetUnixFileMode(path);
        if (File.GetUnixFileMode(fileStream.SafeFileHandle) != rights)
            File.SetUnixFileMode(fileStream.SafeFileHandle, rights);
    }

    /// <summary>
    /// Creates a folder and those it lies in, as far as they are missing.
    /// </summary>
    /// <param name="folder">The full path of the folder.</param>
    /// <param name="createdFolders">Receives each folder as soon as it is created, the outermost first.</param>
    private static void CreateFolders(string? folder, List<string> createdFolders)
    {
        var missingFolders = new Stack<string>();
        for (var path = folder; path is not null && !Directory.Exists(path); path = Path.GetDirectoryName(path))
            missingFolders.Push(path);

        foreach (var missingFolder in missingFolders)
        {
            Directory.CreateDirectory(missingFolder);
            createdFolders.Add(missingFolder);
        }
    }

    /// <summary>
    /// Removes the folders which were created for a file that did not come about, as far as nobody else uses them.
    /// </summary>
    private static void RemoveEmptyFolders(List<string> createdFolders)
    {
        for (var index = createdFolders.Count - 1; index >= 0; index--)
        {
            try
            {
                // Without its content, so that a folder which somebody else wrote into stays:
                Directory.Delete(createdFolders[index], recursive: false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return;
            }
        }
    }
}