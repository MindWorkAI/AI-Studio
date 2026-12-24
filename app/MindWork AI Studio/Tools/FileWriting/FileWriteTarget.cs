using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// A file which may be written, as FileWriteRoots.TryResolveTarget found it. It need not exist.
/// </summary>
/// <param name="Root">The folder of the label the path begins with.</param>
/// <param name="DisplayPath">The path as the model knows it, with the label and the names on the computer of the user, as the Files tools write it.</param>
/// <param name="FullPath">The full path of the file, as the user knows it.</param>
/// <param name="PhysicalPath">The full path with every link along it resolved: what is locked and written, so that writing through a link changes the file it leads to, not the link.</param>
internal sealed record FileWriteTarget(FileSearchRoot Root, string DisplayPath, string FullPath, string PhysicalPath)
{
    /// <summary>
    /// Whether the file exists right now, so that writing it changes something. Asks the file system anew each time.
    /// </summary>
    public bool Exists => File.Exists(this.PhysicalPath);
}