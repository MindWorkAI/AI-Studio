using System.Collections.Concurrent;
using System.Text;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Lets only one writer at a time work on a file.
/// </summary>
/// <remarks>
/// Several chats and agents may write at once. Without a lock, two of them which append to the same file would each read
/// the old content, and the later one would drop what the earlier one wrote. A second writer gets no lock and learns so
/// at once, rather than waiting: once the first one is done, the file is another one than the second writer knew.
/// </remarks>
internal static class FileWriteLocks
{
    //
    // Ignores case and normalization on every system. Where two such names are two files, a writer is refused now and
    // then without need; where they are one, taking them for two would let two writers in:
    //
    private static readonly ConcurrentDictionary<string, FileWriteLock> HELD_LOCKS = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Tries to become the only writer of a file.
    /// </summary>
    /// <param name="physicalPath">The full path of the file with its links resolved, see FileWriteTarget.PhysicalPath.</param>
    /// <returns>The lock, to be disposed once the file is written; null when somebody else writes the file right now.</returns>
    public static FileWriteLock? TryAcquire(string physicalPath)
    {
        var key = physicalPath.Normalize(NormalizationForm.FormC);
        var fileLock = new FileWriteLock(key);
        return HELD_LOCKS.TryAdd(key, fileLock) ? fileLock : null;
    }

    /// <summary>
    /// Gives a lock back. Only the lock which holds the file does so, however often it is disposed.
    /// </summary>
    internal static void Release(string key, FileWriteLock fileLock) => HELD_LOCKS.TryRemove(new(key, fileLock));
}