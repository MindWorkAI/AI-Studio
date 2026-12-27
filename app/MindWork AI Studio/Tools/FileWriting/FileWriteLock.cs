namespace AIStudio.Tools.FileWriting;

/// <summary>
/// The right to write one file, until it is disposed, see FileWriteLocks.
/// </summary>
/// <param name="key">The file, as FileWriteLocks knows it.</param>
internal sealed class FileWriteLock(string key) : IDisposable
{
    public void Dispose() => FileWriteLocks.Release(key, this);
}