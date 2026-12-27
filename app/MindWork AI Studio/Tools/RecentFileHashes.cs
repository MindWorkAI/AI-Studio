namespace AIStudio.Tools;

/// <summary>
/// Computes the hashes of files, and remembers those of the last ones while the files stay as they are.
/// </summary>
/// <remarks>
/// Hashing reads all of a file, which takes seconds for a video of several gigabytes, and minutes on a slow drive. An AI
/// which works through a recording comes back to it with every call. A hash counts only as long as the size and the write
/// time of the file are those it had before it was hashed.
/// </remarks>
internal sealed class RecentFileHashes
{
    /// <summary>
    /// How many hashes stay in memory.
    /// </summary>
    internal const int CAPACITY = 128;

    private readonly Lock guard = new();
    private readonly Dictionary<string, RememberedHash> hashes = new(PathTools.COMPARER);
    private long uses;

    /// <summary>
    /// Returns the hash of the content of a file, see FileContentHash, reading the file only when its hash is not known.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The lowercase hexadecimal SHA-256 hash.</returns>
    public async Task<string> GetAsync(string path, CancellationToken token)
    {
        var stamp = FileStamp.Read(path);
        lock (this.guard)
        {
            if (this.hashes.TryGetValue(path, out var remembered) && remembered.Stamp == stamp)
            {
                this.hashes[path] = remembered with { LastUse = ++this.uses };
                return remembered.Hash;
            }
        }

        var hash = await FileContentHash.ComputeAsync(path, token);

        // Of a file which somebody wrote to meanwhile, the hash may belong to neither the old nor the new content:
        if (!stamp.StillMatches(path))
            return hash;

        lock (this.guard)
        {
            this.hashes[path] = new RememberedHash(stamp, hash, ++this.uses);
            if (this.hashes.Count > CAPACITY)
                this.hashes.Remove(this.hashes.MinBy(entry => entry.Value.LastUse).Key);
        }

        return hash;
    }

    /// <summary>
    /// The hash of a file, as long as the file has the same stamp.
    /// </summary>
    /// <param name="Stamp">The stamp the file had when it was hashed.</param>
    /// <param name="Hash">The hash.</param>
    /// <param name="LastUse">Counts up with every use; the lowest one goes first.</param>
    private sealed record RememberedHash(FileStamp Stamp, string Hash, long LastUse);
}