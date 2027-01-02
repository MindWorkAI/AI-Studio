using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// The folders a tool may write into, and those whose labels it understands.
/// </summary>
/// <param name="KnownRoots">Every folder whose label a path may begin with: those the Files tools reach, under the same labels, and the write folder.</param>
/// <param name="WritableRoots">Those of them which may be written into, together with their subfolders: the folders of the chat which the user opened for writing, then the write folder.</param>
/// <param name="ReadOnlyRoots">Those of them which the user chose for the chat, but only for reading. Nothing is written into them, also when a writable folder holds them.</param>
/// <param name="WriteFolder">The write folder of the settings, which is writable unless the user chose it for the chat for reading only; null when there is none.</param>
/// <param name="WriteFolderIssue">Why there is no write folder; NONE when there is one.</param>
internal sealed record FileWriteRootSet(IReadOnlyList<FileSearchRoot> KnownRoots, IReadOnlyList<FileSearchRoot> WritableRoots, IReadOnlyList<FileSearchRoot> ReadOnlyRoots, FileSearchRoot? WriteFolder, WriteFolderIssue WriteFolderIssue)
{
    /// <summary>
    /// No folder at all, e.g., before the settings of the tools are loaded.
    /// </summary>
    public static readonly FileWriteRootSet EMPTY = new([], [], [], null, WriteFolderIssue.NOT_SET);

    /// <summary>
    /// The folder which AI Studio keeps for the files of the work behind the chat, see FileWriteScope.OwnFolder; null when there is none.
    /// </summary>
    public FileSearchRoot? OwnFolder { get; init; }

    /// <summary>
    /// Finds the innermost folder which may be written into and holds the given one, or is it.
    /// </summary>
    /// <param name="folder">The full path of the folder.</param>
    /// <returns>The folder; null when the given one may not be written into.</returns>
    public FileSearchRoot? FindWritableRoot(string folder)
    {
        var innermostRoot = this.WritableRoots.Concat(this.ReadOnlyRoots)
            .Where(root => string.Equals(root.FolderPath, folder, PathTools.COMPARISON) || PathTools.IsInsideDirectory(root.FolderPath, folder))
            .MaxBy(root => root.FolderPath.Length);

        return innermostRoot is null || this.ReadOnlyRoots.Contains(innermostRoot) ? null : innermostRoot;
    }

    /// <summary>
    /// Whether a file may be written at a place, by the folders alone.
    /// </summary>
    /// <remarks>
    /// The innermost folder decides, so the user can keep a folder inside a writable one for reading only, and the other
    /// way around. Links are followed on both sides, since they may lead from one folder into another one; when two
    /// folders lead to the same place, the one which is only read counts.
    /// </remarks>
    /// <param name="physicalPath">The full path of the file, with all links followed.</param>
    public bool MayWriteTo(string physicalPath) => LengthOfInnermost(this.WritableRoots, physicalPath) > LengthOfInnermost(this.ReadOnlyRoots, physicalPath);

    private static int LengthOfInnermost(IReadOnlyList<FileSearchRoot> roots, string physicalPath) => roots
        .Select(root => PathTools.ResolveLinks(root.FolderPath))
        .Where(folder => PathTools.IsInsideDirectory(folder, physicalPath))
        .Select(folder => folder.Length)
        .DefaultIfEmpty(0)
        .Max();

    /// <summary>
    /// Lists the folders which the settings contribute to a chat, each with what the AI may do there.
    /// </summary>
    /// <remarks>
    /// A folder which the user chose for the chat as well is left out: then the right it has there counts.
    /// </remarks>
    /// <param name="readsFiles">Whether the AI reads files in the chat, so that the fixed folders count.</param>
    /// <param name="writesFiles">Whether the AI writes files in the chat, so that the write folder counts.</param>
    /// <param name="chatFolders">The folders the user chose for the chat.</param>
    public IReadOnlyList<ChatFolder> FindFoldersOfSettings(bool readsFiles, bool writesFiles, IReadOnlyList<ChatFolder> chatFolders)
    {
        var chosenPaths = chatFolders.Select(folder => FileSearchRoots.NormalizeFolderPath(folder.Path)).OfType<string>().ToHashSet(PathTools.COMPARER);
        return
        [
            ..this.KnownRoots
                .Where(root => (readsFiles && root.Kind is FileSearchRootKind.FIXED) || (writesFiles && root == this.WriteFolder))
                .Where(root => !chosenPaths.Contains(root.FolderPath))
                .Select(root => new ChatFolder { Path = root.FolderPath, Access = writesFiles && this.WritableRoots.Contains(root) ? ChatFolderAccess.READ_AND_WRITE : ChatFolderAccess.READ })
        ];
    }

    /// <summary>
    /// Finds the folders whose files may be found and read while files may be written into the writable ones.
    /// </summary>
    /// <remarks>
    /// All known folders, under the same labels, so the path of a written file always opens it for reading as well. The
    /// write folder is left out until the first file creates it, and while another folder reaches it anyway: a search
    /// would list the same folder under two names otherwise. Lying inside another folder is not enough for that, since
    /// the tools enter no hidden folder in between, and follow no link which leads out of the other folder. The folder which
    /// AI Studio keeps for the work stays in any case, since its label is not its path in the other folder.
    /// </remarks>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    public IReadOnlyList<FileSearchRoot> FindReadableRoots(IReadOnlyList<string> exclusions) =>
    [
        ..this.KnownRoots.Where(root => root.Kind is not FileSearchRootKind.WRITE || (Directory.Exists(root.FolderPath) && (root == this.OwnFolder || !this.KnownRoots.Any(otherRoot => Reaches(otherRoot, root, exclusions)))))
    ];

    private static bool Reaches(FileSearchRoot root, FileSearchRoot innerRoot, IReadOnlyList<string> exclusions) =>
        PathTools.IsInsideDirectory(root.FolderPath, innerRoot.FolderPath) &&
        FileSearchRoots.TryResolveStart(root, Path.GetRelativePath(root.FolderPath, innerRoot.FolderPath), exclusions, out _, out _);
}