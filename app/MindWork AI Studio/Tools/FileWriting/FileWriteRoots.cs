using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Decides which folders the tools may write into, and which file a path of a model names there.
/// </summary>
/// <remarks>
/// The counterpart of FileSearchRoots, which does the same for reading. The labels are the same on both sides, so a path
/// which find_files wrote names the file for writing as well, and the path of a written file opens it for reading.
/// </remarks>
internal static class FileWriteRoots
{
    /// <summary>
    /// Finds the folders to write into.
    /// </summary>
    /// <remarks>
    /// The fixed folders of the Files tools are known, but not written into: the user named them for reading, and the home
    /// folder is one of them by default. A folder of the chat was chosen for this chat on purpose, so its right counts,
    /// also when it is a fixed folder or the write folder as well. The write folder need not exist, as long as the folder
    /// it lies in does: the first file creates it. Inside a folder the Files tools reach, its label is its path there,
    /// e.g., ~/Documents/AI Studio, so that the model reads its own files by the path it wrote them to.
    /// </remarks>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="fixedFolders">The fixed folders of the Files tools.</param>
    /// <param name="chatFolders">The folders the user chose for the chat, each with what the AI may do there.</param>
    /// <param name="writeFolder">The write folder, see WriteFolder.Resolve; null when there is none.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <param name="scope">The folders the work behind the chat sets, its own one included; null when it sets none. They replace the folders of the chat and the write folder, so nothing is written there.</param>
    public static FileWriteRootSet Resolve(string? homeFolder, IReadOnlyList<FolderListEntry> fixedFolders, IReadOnlyList<ChatFolder> chatFolders, FolderListEntry? writeFolder, IReadOnlyList<string> exclusions, FileWriteScope? scope = null)
    {
        var searchedRoots = FileSearchRoots.Resolve(homeFolder, fixedFolders, [..chatFolders.Select(folder => folder.Path), ..scope?.Folders ?? []], exclusions).Roots;
        if (scope is not null)
        {
            var ownRoot = FindOwnFolder(scope, homeFolder, searchedRoots);
            if (ownRoot is null)
                return new FileWriteRootSet(searchedRoots, FindRoots(searchedRoots, scope.Folders), [], null, WriteFolderIssue.NOT_SET);

            IReadOnlyList<FileSearchRoot> knownRoots = searchedRoots.Contains(ownRoot) ? searchedRoots : [..searchedRoots, ownRoot];
            return new FileWriteRootSet(knownRoots, FindRoots(knownRoots, [..scope.Folders, ownRoot.FolderPath]), [], null, WriteFolderIssue.NOT_SET) { OwnFolder = ownRoot };
        }

        var chatRoots = FindRoots(searchedRoots, FindPaths(chatFolders, ChatFolderAccess.READ_AND_WRITE));
        var readOnlyRoots = FindRoots(searchedRoots, FindPaths(chatFolders, ChatFolderAccess.READ));
        if (writeFolder is null)
            return new FileWriteRootSet(searchedRoots, chatRoots, readOnlyRoots, null, WriteFolderIssue.NOT_SET);

        if (writeFolder.FullPath is null || FileSearchRoots.NormalizeFolderPath(writeFolder.FullPath) is not { } writeFolderPath)
            return new FileWriteRootSet(searchedRoots, chatRoots, readOnlyRoots, null, WriteFolderIssue.NOT_ON_THIS_COMPUTER);

        if (!Directory.Exists(writeFolderPath) && !Directory.Exists(Path.GetDirectoryName(writeFolderPath)))
            return new FileWriteRootSet(searchedRoots, chatRoots, readOnlyRoots, null, WriteFolderIssue.MISSING);

        if (FileSearchRoots.IsExcludedFolder(writeFolderPath, homeFolder, exclusions))
            return new FileWriteRootSet(searchedRoots, chatRoots, readOnlyRoots, null, WriteFolderIssue.EXCLUDED);

        if (FindRoot(searchedRoots, writeFolderPath) is { } searchedRoot)
            return new FileWriteRootSet(searchedRoots, chatRoots.Contains(searchedRoot) || readOnlyRoots.Contains(searchedRoot) ? chatRoots : [..chatRoots, searchedRoot], readOnlyRoots, searchedRoot, WriteFolderIssue.NONE);

        var containingRoot = searchedRoots
            .Where(root => PathTools.IsInsideDirectory(root.FolderPath, writeFolderPath))
            .MaxBy(root => root.FolderPath.Length);

        var writeRoot = containingRoot is null
            ? FileSearchRoots.CreateRoot(writeFolderPath, homeFolder is null ? null : FileSearchRoots.NormalizeFolderPath(homeFolder), FileSearchRootKind.WRITE, new HashSet<string>(searchedRoots.Select(root => root.Label), StringComparer.OrdinalIgnoreCase))
            : new FileSearchRoot(FileSearchRoots.DisplayPathOf(containingRoot, writeFolderPath), writeFolderPath, false, FileSearchRootKind.WRITE);

        return new FileWriteRootSet([..searchedRoots, writeRoot], [..chatRoots, writeRoot], readOnlyRoots, writeRoot, WriteFolderIssue.NONE);
    }

    /// <summary>
    /// Finds the folder which AI Studio keeps for the files of the work behind a chat, see FileWriteScope.OwnFolder.
    /// </summary>
    /// <remarks>
    /// The list of excluded files and folders does not leave it out, whatever names lead to it: an entry such as output/
    /// means the folders of the user. Inside of it, the list counts as everywhere. Its label is its name, not its path in
    /// another folder, so that instructions can name it.
    /// </remarks>
    /// <param name="scope">The limits of the work; null when it has none.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="otherRoots">The folders which are known already.</param>
    /// <returns>The folder, which need not exist yet; null when there is none, or when the folder it lies in is gone.</returns>
    public static FileSearchRoot? FindOwnFolder(FileWriteScope? scope, string? homeFolder, IReadOnlyList<FileSearchRoot> otherRoots)
    {
        if (scope?.OwnFolder is null || FileSearchRoots.NormalizeFolderPath(scope.OwnFolder) is not { } folderPath)
            return null;

        if (!Directory.Exists(folderPath) && !Directory.Exists(Path.GetDirectoryName(folderPath)))
            return null;

        return FindRoot(otherRoots, folderPath) ?? FileSearchRoots.CreateRoot(folderPath, homeFolder is null ? null : FileSearchRoots.NormalizeFolderPath(homeFolder), FileSearchRootKind.WRITE, new HashSet<string>(otherRoots.Select(root => root.Label), StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Finds the file which a path names that somebody else wrote, such as a model, for writing it. The file need not exist.
    /// </summary>
    /// <remarks>
    /// The path is written as for reading, see FileSearchRoots.TryResolveFile, and follows the same rules: it stays inside
    /// the folder of its label, also through links, and names nothing hidden or excluded, since the Files tools would never
    /// find such a file again. A name which exists in the other normalization (NFC or NFD) is the existing one; a new name
    /// is composed (NFC). New names have to be portable, see PortableFileNames. Finally, the place the path leads to has
    /// to lie in a folder which may be written into and in none of AI Studio or of the operating system, except for the one
    /// which AI Studio keeps for the files of this work.<br/><br/>
    /// The answer holds for this moment only: whoever writes asks again right before, holding the lock of the file.
    /// </remarks>
    /// <param name="roots">The folders.</param>
    /// <param name="path">The path, beginning with the label of one of the folders.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="target">The file; null when the path names none which may be written.</param>
    /// <param name="issue">Why the path names no file which may be written; NONE when it names one.</param>
    /// <returns>Whether the path names a file which may be written.</returns>
    public static bool TryResolveTarget(FileWriteRootSet roots, string path, IReadOnlyList<string> exclusions, string? homeFolder, out FileWriteTarget? target, out FileWriteTargetIssue issue)
    {
        target = null;
        if (!FileSearchRoots.TryFindLabel(roots.KnownRoots, path, out var root, out var relativePath))
        {
            issue = FileWriteTargetIssue.UNKNOWN_FOLDER;
            return false;
        }

        if (!TryResolveInside(root, relativePath, out _, out issue))
            return false;

        if (relativePath.Length is 0 || relativePath[^1] is '/' or '\\')
        {
            issue = FileWriteTargetIssue.NOT_A_FILE;
            return false;
        }

        // The names found so go through the check of the links again, since those along them may differ:
        if (!TryFollowNames(root.FolderPath, relativePath, out var followedPath, out issue) || !TryResolveInside(root, Path.GetRelativePath(root.FolderPath, followedPath), out var fullPath, out issue))
            return false;

        var physicalPath = PathTools.ResolveLinks(fullPath);
        issue = Check(roots, root, fullPath, physicalPath, exclusions, homeFolder);
        if (issue is not FileWriteTargetIssue.NONE)
            return false;

        target = new FileWriteTarget(root, FileSearchRoots.DisplayPathOf(root, fullPath), fullPath, physicalPath);
        return true;
    }

    private static FileWriteTargetIssue Check(FileWriteRootSet roots, FileSearchRoot root, string fullPath, string physicalPath, IReadOnlyList<string> exclusions, string? homeFolder)
    {
        if (Directory.Exists(physicalPath))
            return FileWriteTargetIssue.NOT_A_FILE;

        if (!PortableFileNames.FitsAtomicWrite(Path.GetFileName(physicalPath)))
            return FileWriteTargetIssue.NAME_TOO_LONG;

        var everyFile = new FolderFileSelection(["*"], exclusions, true, false, int.MaxValue);
        if (everyFile.LeavesOutFileAt(root.FolderPath, fullPath) || everyFile.LeavesOutFileAt(PathTools.ResolveLinks(root.FolderPath), physicalPath))
            return FileWriteTargetIssue.LEFT_OUT;

        if (ProtectedFolders.Contain(physicalPath, homeFolder, roots.OwnFolder?.FolderPath))
            return FileWriteTargetIssue.PROTECTED_FOLDER;

        //
        // The label may be that of a folder which is only read, such as the home folder, and a link may lead from a
        // folder which may be written into to one which may not, so only the place the path leads to counts:
        //
        return roots.MayWriteTo(physicalPath) ? FileWriteTargetIssue.NONE : FileWriteTargetIssue.READ_ONLY_FOLDER;
    }

    /// <summary>
    /// Follows a path name by name, as far as it exists, and checks the names which would be new.
    /// </summary>
    private static bool TryFollowNames(string rootPath, string relativePath, out string followedPath, out FileWriteTargetIssue issue)
    {
        followedPath = rootPath;
        issue = FileWriteTargetIssue.NONE;
        var names = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var exists = true;
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            var existingPath = exists ? FindEntry(followedPath, name) : null;

            // Windows finds a stream or a device under such a name, so there, existing is no excuse:
            if ((existingPath is null || OperatingSystem.IsWindows()) && !PortableFileNames.IsPortable(name))
            {
                issue = FileWriteTargetIssue.INVALID_NAME;
                return false;
            }

            if (existingPath is not null && index < names.Length - 1 && File.Exists(existingPath))
            {
                issue = FileWriteTargetIssue.FOLDER_IS_A_FILE;
                return false;
            }

            exists = existingPath is not null;
            followedPath = existingPath ?? Path.Combine(followedPath, FileSearchRoots.Compose(name));
        }

        return true;
    }

    private static string? FindEntry(string folderPath, string name)
    {
        var path = Path.Combine(folderPath, name);
        return Path.Exists(path) ? path : FileSearchRoots.FindByComposedNames(folderPath, path);
    }

    private static bool TryResolveInside(FileSearchRoot root, string relativePath, out string fullPath, out FileWriteTargetIssue issue)
    {
        if (PathTools.TryResolveInsideDirectory(root.FolderPath, relativePath, out fullPath, out var pathIssue))
        {
            issue = FileWriteTargetIssue.NONE;
            return true;
        }

        issue = pathIssue is RelativePathIssue.LEADS_OUTSIDE ? FileWriteTargetIssue.LEADS_OUTSIDE : FileWriteTargetIssue.INVALID_PATH;
        return false;
    }

    private static List<string> FindPaths(IReadOnlyList<ChatFolder> chatFolders, ChatFolderAccess access) => chatFolders.Where(folder => folder.Access == access).Select(folder => folder.Path).ToList();

    private static List<FileSearchRoot> FindRoots(IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> folderPaths) => folderPaths
        .Select(FileSearchRoots.NormalizeFolderPath)
        .Select(fullPath => FindRoot(roots, fullPath))
        .OfType<FileSearchRoot>()
        .Distinct()
        .ToList();

    private static FileSearchRoot? FindRoot(IReadOnlyList<FileSearchRoot> roots, string? fullPath) => fullPath is null ? null : roots.FirstOrDefault(root => string.Equals(root.FolderPath, fullPath, PathTools.COMPARISON));
}