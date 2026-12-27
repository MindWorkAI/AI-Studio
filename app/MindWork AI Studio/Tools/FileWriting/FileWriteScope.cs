namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Where the tools may write files on behalf of work which sets its own limits, such as an agent, and how much.
/// </summary>
/// <remarks>
/// A chat sets none: there, the folders of the chat and the write folder of the settings count, and the user confirms the
/// calls. Work which runs out of sight hands one scope to all of its threads, see ChatThread.RuntimeFileWriteScope, so
/// that they share the budget. Its folders replace those of the chat and the settings.
/// </remarks>
/// <param name="folders">The full paths of the folders to write into, subfolders included.</param>
/// <param name="maxFiles">How many files may be written altogether; writing the same file again counts again.</param>
/// <param name="maxBytes">How many bytes may be written altogether.</param>
public sealed class FileWriteScope(IReadOnlyList<string> folders, int maxFiles, long maxBytes)
{
    private readonly Lock budgetLock = new();

    private int reservedFiles;
    private long reservedBytes;

    /// <summary>
    /// The full paths of the folders to write into, subfolders included.
    /// </summary>
    public IReadOnlyList<string> Folders => folders;

    /// <summary>
    /// How many bytes are left, for a writer which learns the size of its file only while writing it.
    /// </summary>
    public long RemainingBytes
    {
        get
        {
            lock (this.budgetLock)
                return maxBytes - this.reservedBytes;
        }
    }

    /// <summary>
    /// Takes one file of this size out of the budget, before it is written.
    /// </summary>
    /// <param name="bytes">How many bytes the file adds.</param>
    /// <returns>False when the budget does not suffice; then nothing is taken.</returns>
    public bool TryReserve(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (this.budgetLock)
        {
            if (this.reservedFiles >= maxFiles || bytes > maxBytes - this.reservedBytes)
                return false;

            this.reservedFiles++;
            this.reservedBytes += bytes;
            return true;
        }
    }

    /// <summary>
    /// Gives back what TryReserve took, for a file which was not written after all.
    /// </summary>
    /// <param name="bytes">The bytes TryReserve took.</param>
    public void Release(long bytes)
    {
        lock (this.budgetLock)
        {
            this.reservedFiles--;
            this.reservedBytes -= bytes;
        }
    }
}