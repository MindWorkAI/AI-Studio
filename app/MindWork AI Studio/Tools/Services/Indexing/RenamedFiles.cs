namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Finds the stored files which vanished from the disk only since they were renamed or moved within their data source.
/// </summary>
/// <remarks>
/// Renaming a file, or moving it to another folder of the same volume, keeps its size and the time of
/// its last write. A new file with the size, the time, and the extension of a vanished one is
/// therefore most likely that file under another name. It keeps the chunks and vectors the index
/// holds of it, instead of being embedded anew, which takes as long as it took the first time and,
/// with a cloud provider, costs money.<br/><br/>
/// Where the index knows the hash of the content of the vanished files, a new file has to show the
/// same hash, which costs reading it once, far less than embedding it. Files indexed before that hash
/// was kept are paired only where size, time, and extension leave no doubt, as when a whole folder
/// moves, cf. FileSourceIndexer.FindRelocatedFile.
/// </remarks>
internal static class RenamedFiles
{
    /// <summary>
    /// Groups the vanished files with the new files which may be them under another name.
    /// </summary>
    /// <param name="manifest">What the index stores about the data source.</param>
    /// <param name="vanishedPaths">The stored paths whose files are no longer on the disk, cf. FileSourceIndexer.GetVanishedFiles.</param>
    /// <param name="files">The files a run found.</param>
    /// <returns>The groups which hold at least one vanished and one new file, sorted by their first vanished path.</returns>
    public static List<RenameCandidates> FindCandidates(DataSourceEmbeddingManifest manifest, IEnumerable<string> vanishedPaths, IEnumerable<FileInfo> files)
    {
        // Only a file with an identity in both stores can move, cf. IndexedDocumentIds.CreateParentId:
        var vanishedByKey = vanishedPaths
            .Where(path => manifest.Files.TryGetValue(path, out var record) && record.ParentFileId is not null)
            .GroupBy(path => KeyOf(manifest.Files[path].FileSize, manifest.Files[path].LastWriteUtc.UtcDateTime, RelocatedFilePaths.GetStoredFileName(path)))
            .ToDictionary(group => group.Key, group => group.Order(StringComparer.Ordinal).ToList());

        if (vanishedByKey.Count == 0)
            return [];

        // A path the index knows in any way is no new file, since a row moved there would meet the row it has:
        var newByKey = files
            .Where(file => !manifest.Files.ContainsKey(file.FullName) && !manifest.UnfinishedFiles.Contains(file.FullName) && !manifest.PermanentFailures.ContainsKey(file.FullName))
            .GroupBy(file => KeyOf(file.Length, file.LastWriteTimeUtc, file.Name))
            .Where(group => vanishedByKey.ContainsKey(group.Key))
            .ToDictionary(group => group.Key, group => group.OrderBy(file => file.FullName, StringComparer.Ordinal).ToList());

        return
        [
            ..newByKey
                .Select(entry => new RenameCandidates(vanishedByKey[entry.Key], entry.Value, vanishedByKey[entry.Key].All(path => ContentHashOf(manifest.Files[path]) is not null)))
                .OrderBy(candidates => candidates.OldPaths[0], StringComparer.Ordinal)
        ];
    }

    /// <summary>
    /// Pairs the vanished files of a group with the new files they became.
    /// </summary>
    /// <param name="manifest">What the index stores about the data source.</param>
    /// <param name="candidates">The group.</param>
    /// <param name="contentHashes">The hashes of the contents of the new files by their full paths, cf. FileContentHash, when the group compares contents.</param>
    /// <returns>The renamed files; none when the group leaves a doubt.</returns>
    public static List<RenamedFile> Pair(DataSourceEmbeddingManifest manifest, RenameCandidates candidates, IReadOnlyDictionary<string, string> contentHashes)
    {
        if (!candidates.ComparesContent)
            return candidates is { OldPaths.Count: 1, NewFiles.Count: 1 } ? [new(candidates.OldPaths[0], manifest.Files[candidates.OldPaths[0]], candidates.NewFiles[0])] : [];

        var unpairedPaths = candidates.OldPaths.ToList();
        var renamedFiles = new List<RenamedFile>();
        foreach (var file in candidates.NewFiles)
        {
            if (!contentHashes.TryGetValue(file.FullName, out var contentHash))
                continue;

            var oldPath = unpairedPaths.FirstOrDefault(path => string.Equals(ContentHashOf(manifest.Files[path]), contentHash, StringComparison.Ordinal));
            if (oldPath is null)
                continue;

            unpairedPaths.Remove(oldPath);
            renamedFiles.Add(new(oldPath, manifest.Files[oldPath], file));
        }

        return renamedFiles;
    }

    /// <remarks>
    /// The transcript of an audio or video file is filed under the hash of its content, so a
    /// recording indexed before that hash was kept knows it all the same, cf. FileSourceIndexer.ReadOrCreateTranscriptAsync.
    /// </remarks>
    private static string? ContentHashOf(EmbeddedFileRecord record) => record.ContentHash ?? record.TranscriptKey;

    private static string KeyOf(long size, DateTime lastWriteUtc, string fileName) => $"{size}|{lastWriteUtc.Ticks}|{Path.GetExtension(fileName).ToLowerInvariant()}";
}