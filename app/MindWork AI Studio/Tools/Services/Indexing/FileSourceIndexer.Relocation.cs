using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.Services.Indexing;

internal sealed partial class FileSourceIndexer
{
    /// <summary>
    /// Reconnects unchanged files before enumeration and missing-file cleanup. In particular, media
    /// must already be known under their new paths when enumeration asks whether they need transcription.
    /// </summary>
    private async Task<bool> RelocateStoredFilesAsync(IndexedRunContext context, IDataSource dataSource, CancellationToken token)
    {
        DocumentRunProgress? progress = null;
        var relocatedFiles = new List<RenamedFile>();
        try
        {
            foreach (var (oldPath, record) in context.Manifest.Files.ToArray())
            {
                token.ThrowIfCancellationRequested();
                var file = FindRelocatedFile(dataSource, oldPath, record);
                if (file is null || record.ParentFileId is null || (!DataSourceEmbeddingManifest.PATH_COMPARER.Equals(oldPath, file.FullName) && context.Manifest.Files.ContainsKey(file.FullName)))
                    continue;

                progress ??= DocumentRunProgress.FromStoredState(context, context.Manifest.Files.Count, logger);
                if (progress.HasDoneItsShare(DateTimeOffset.UtcNow))
                    return false;
                progress.Publish();

                var relocatedFile = new RenamedFile(oldPath, record, file);
                await this.MoveStoredFileAsync(context, dataSource, relocatedFile, token);
                relocatedFiles.Add(relocatedFile);
            }

            return true;
        }
        finally
        {
            this.LogMovedFiles(dataSource, relocatedFiles, "relocated");
        }
    }

    /// <summary>
    /// Moves the stored files which a run finds under another name within the data source, before it
    /// counts what vanished and removes it.
    /// </summary>
    /// <remarks>
    /// Renaming files, or moving a subfolder within the data source, leaves the index with paths
    /// which no longer exist, and the files under paths it does not know. Without this, every one of
    /// them would leave the index and be embedded anew, cf. RenamedFiles. Only once a step got
    /// through every candidate, the run removes what is left, so a step which ends early removes nothing.
    /// </remarks>
    /// <param name="context">The run.</param>
    /// <param name="dataSource">The data source.</param>
    /// <param name="inputFiles">The files this run found.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>False when the step did its share before it got through every candidate.</returns>
    private async Task<bool> MoveRenamedFilesAsync(IndexedRunContext context, IDataSource dataSource, FileEnumerationResult inputFiles, CancellationToken token)
    {
        var manifest = context.Manifest;
        var candidateGroups = RenamedFiles.FindCandidates(manifest, GetVanishedFiles(GetGoneFiles(manifest.Files.Keys, inputFiles.Files, inputFiles.OutOfReachDirectories)), inputFiles.Files);
        if (candidateGroups.Count == 0)
            return true;

        var progress = DocumentRunProgress.FromStoredState(context, manifest.Files.Count, logger, inputFiles.GitRepositories);
        progress.Publish();

        var renamedFiles = new List<RenamedFile>();
        try
        {
            foreach (var candidates in candidateGroups)
            {
                // Asked per group only, so every step gets through at least one, however long its hashes take:
                if (progress.HasDoneItsShare(DateTimeOffset.UtcNow))
                    return false;

                var contentHashes = new Dictionary<string, string>(StringComparer.Ordinal);
                if (candidates.ComparesContent)
                {
                    foreach (var file in candidates.NewFiles)
                    {
                        // A file which is gone or cannot be read now is no rename, and the run treats it as it would without this:
                        if (await TryComputeContentHashAsync(file, token) is { } contentHash)
                            contentHashes[file.FullName] = contentHash;
                    }
                }

                foreach (var renamedFile in RenamedFiles.Pair(manifest, candidates, contentHashes))
                {
                    await this.MoveStoredFileAsync(context, dataSource, renamedFile, token);
                    renamedFiles.Add(renamedFile);
                }
            }

            return true;
        }
        finally
        {
            this.LogMovedFiles(dataSource, renamedFiles, "renamed or moved within the data source");
        }
    }

    /// <summary>
    /// Moves what both stores hold of a file to its new path, and keeps its chunks and vectors.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="dataSource">The data source.</param>
    /// <param name="movedFile">The stored file and where it is now.</param>
    /// <param name="token">The cancellation token.</param>
    private async Task MoveStoredFileAsync(IndexedRunContext context, IDataSource dataSource, RenamedFile movedFile, CancellationToken token)
    {
        var (oldPath, record, file) = movedFile;
        var relativePath = this.TryGetRelativePath(dataSource, file);

        // Use the metadata which passed the reuse check. If the file changes during these
        // writes, enumeration must see a different fingerprint and index its new content.
        var fingerprint = BuildFileMetadataHash(file.FullName, file.Name, record.LastWriteUtc.UtcDateTime, record.FileSize);

        // Vectors first, then SQLite. Selecting by the unchanged parent id makes this safe to
        // retry if cancellation or a crash falls between the two writes. A failure aborts the
        // run before missing-file cleanup can remove the documents we are reconnecting.
        await context.VectorStore.RelocateEmbeddingFileAsync(context.CollectionName, record.ParentFileId!, file.FullName, relativePath, fingerprint, token);
        token.ThrowIfCancellationRequested();
        await context.IndexStore.RelocateFileAsync(dataSource.Id, record.ParentFileId!, file.FullName, relativePath, fingerprint, token);
        context.Manifest.Files.Remove(oldPath);
        context.Manifest.Files[file.FullName] = record with { Fingerprint = fingerprint, RelativePath = relativePath };
    }

    private static async Task<string?> TryComputeContentHashAsync(FileInfo file, CancellationToken token)
    {
        try
        {
            return await FileContentHash.ComputeAsync(file.FullName, token);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Logs the files a step moved, once per step, since a moved folder moves thousands of them at once.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="movedFiles">The files the step moved.</param>
    /// <param name="how">How the files came to their new paths, for the log.</param>
    private void LogMovedFiles(IDataSource dataSource, IReadOnlyList<RenamedFile> movedFiles, string how)
    {
        if (movedFiles.Count == 0)
            return;

        logger.LogInformation(
            "Reused the stored embeddings of {MovedFiles} file(s) of data source '{DataSourceName}' ({DataSourceId}), which were {How}. Examples={MovedExamples}.",
            movedFiles.Count,
            dataSource.Name,
            dataSource.Id,
            how,
            string.Join(", ", movedFiles.Take(MAX_LOGGED_EXCLUDED_FILE_EXAMPLES).Select(movedFile => $"'{movedFile.OldPath}' -> '{movedFile.File.FullName}'")));
    }

    /// <summary>
    /// Uses the same size and modification-time check as ordinary indexing, matching a folder's
    /// documents by relative path. It never searches another folder for a missing document.
    /// </summary>
    /// <remarks>
    /// A stored path which still lies below the selected folder stays as it is: it points at its
    /// file, and a file which is gone from there is gone. Mapping it through its old relative path
    /// would move it, e.g., when the selected folder grows to its parent. A copy at the mapped place
    /// would then take over the identity of the document while the original is indexed anew.
    /// Checking this first also spares every run of an unmoved folder resolving each stored path.
    /// </remarks>
    internal static FileInfo? FindRelocatedFile(IDataSource dataSource, string oldPath, EmbeddedFileRecord record)
    {
        if (record.ParentFileId is null)
            return null;

        string targetPath;
        switch (dataSource)
        {
            case DataSourceLocalFile localFile when RelocatedFilePaths.IsLocalAbsolute(localFile.FilePath):
                targetPath = Path.GetFullPath(localFile.FilePath);
                break;

            case DataSourceLocalDirectory localDirectory when RelocatedFilePaths.IsBelow(localDirectory.Path, oldPath):
                return null;

            case DataSourceLocalDirectory localDirectory:
                var resolvedPath = RelocatedFilePaths.Resolve(localDirectory.Path, oldPath, record.RelativePath);
                if (resolvedPath is null)
                    return null;
                targetPath = resolvedPath;
                break;

            default:
                return null;
        }

        if (string.Equals(oldPath, targetPath, StringComparison.Ordinal)
            || !string.Equals(Path.GetExtension(RelocatedFilePaths.GetStoredFileName(oldPath)), Path.GetExtension(targetPath), StringComparison.OrdinalIgnoreCase))
            return null;

        var file = new FileInfo(targetPath);
        return file.Exists && file.Length == record.FileSize && file.LastWriteTimeUtc == record.LastWriteUtc.UtcDateTime ? file : null;
    }
}
