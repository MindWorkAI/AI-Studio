using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// The folders a tool may write into, and those whose labels it understands.
/// </summary>
/// <param name="KnownRoots">Every folder whose label a path may begin with: those the Files tools reach, under the same labels, and the write folder.</param>
/// <param name="WritableRoots">Those of them which may be written into, together with their subfolders: the folders of the chat, then the write folder.</param>
/// <param name="WriteFolder">The write folder of the settings among the writable ones; null when there is none.</param>
/// <param name="WriteFolderIssue">Why the write folder is not among them; NONE when it is.</param>
internal sealed record FileWriteRootSet(IReadOnlyList<FileSearchRoot> KnownRoots, IReadOnlyList<FileSearchRoot> WritableRoots, FileSearchRoot? WriteFolder, WriteFolderIssue WriteFolderIssue)
{
    /// <summary>
    /// Finds the folders whose files may be found and read while files may be written into the writable ones.
    /// </summary>
    /// <remarks>
    /// All known folders, under the same labels, so the path of a written file always opens it for reading as well. The
    /// write folder is left out until the first file creates it, and while another folder reaches it anyway: a search
    /// would list the same folder under two names otherwise. Lying inside another folder is not enough for that, since
    /// the tools enter no hidden folder in between, and follow no link which leads out of the other folder.
    /// </remarks>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    public IReadOnlyList<FileSearchRoot> FindReadableRoots(IReadOnlyList<string> exclusions) =>
    [
        ..this.KnownRoots.Where(root => root.Kind is not FileSearchRootKind.WRITE || (Directory.Exists(root.FolderPath) && !this.KnownRoots.Any(otherRoot => Reaches(otherRoot, root, exclusions))))
    ];

    private static bool Reaches(FileSearchRoot root, FileSearchRoot innerRoot, IReadOnlyList<string> exclusions) =>
        PathTools.IsInsideDirectory(root.FolderPath, innerRoot.FolderPath) &&
        FileSearchRoots.TryResolveStart(root, Path.GetRelativePath(root.FolderPath, innerRoot.FolderPath), exclusions, out _, out _);
}