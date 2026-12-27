using AIStudio.Tools.Git;

namespace AIStudio.Tools;

/// <summary>
/// Enumerates files with the directory rules shared by folder-based features.
/// </summary>
/// <remarks>
/// Hidden files and folders follow the convention of a shell: a file or folder is hidden when its
/// name begins with a dot or when the operating system marks it as hidden. Unless they are asked
/// for, hidden folders are not entered and hidden files are not returned, just as * in a shell
/// does not match .env. A caller can still ask for single hidden files, e.g., because a file
/// pattern begins with a dot itself, as .gitignore does.
///
/// The metadata of operating systems, such as Thumbs.db or __MACOSX, is never returned, cf.
/// FileExclusions.
///
/// The order is fixed: the files of a folder come first, then its subfolders one after the other,
/// each with everything in it. Files and subfolders are sorted ordinally by their names, i.e., by
/// the code points of the names as the file system returns them, without normalizing them. So two
/// enumerations of a folder which did not change return the same files in the same order, which
/// lets a caller page through them without keeping any state.
/// </remarks>
internal static class DirectoryFileTraversal
{
    /// <summary>
    /// What the name of a hidden file or folder begins with on macOS and Linux.
    /// </summary>
    public const char HIDDEN_NAME_PREFIX = '.';

    private const FileAttributes ALWAYS_SKIPPED_DIRECTORY_ATTRIBUTES =
        FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.System;

    /// <summary>
    /// Enumerates the paths of the files below an explicitly selected root, as EnumerateFileEntries
    /// does.
    /// </summary>
    /// <param name="rootPath">The selected folder.</param>
    /// <param name="includeSubdirectories">Whether files in subfolders are returned as well.</param>
    /// <param name="includeHiddenFilesAndFolders">Whether hidden files are returned and hidden folders are entered.</param>
    /// <param name="includeHiddenFile">Asked for each hidden file while hidden files and folders are left out: whether this one is wanted anyway.</param>
    /// <param name="includeDirectory">Whether a subfolder is entered at all.</param>
    /// <param name="reportInaccessibleDirectory">Told about every folder which could not be read.</param>
    /// <returns>The full paths of the files.</returns>
    public static IEnumerable<string> EnumerateFiles(
        string rootPath,
        bool includeSubdirectories,
        bool includeHiddenFilesAndFolders,
        Func<string, bool>? includeHiddenFile = null,
        Func<string, bool>? includeDirectory = null,
        Action<string, Exception>? reportInaccessibleDirectory = null) => EnumerateFileEntries(
        rootPath,
        includeSubdirectories,
        includeHiddenFilesAndFolders,
        includeHiddenFile,
        includeDirectory,
        reportInaccessibleDirectory).Select(file => file.FullName);

    /// <summary>
    /// Enumerates the files below an explicitly selected root. The root itself is always read, even
    /// when it is hidden; the options apply to everything in it.
    /// </summary>
    /// <remarks>
    /// The entries carry what the enumeration of their folder read anyway, such as the attributes,
    /// the size, and the time of the last change, so a caller who needs them makes no call of its
    /// own per file.
    /// </remarks>
    /// <param name="rootPath">The selected folder.</param>
    /// <param name="includeSubdirectories">Whether files in subfolders are returned as well.</param>
    /// <param name="includeHiddenFilesAndFolders">Whether hidden files are returned and hidden folders are entered.</param>
    /// <param name="includeHiddenFile">Asked for each hidden file while hidden files and folders are left out: whether this one is wanted anyway.</param>
    /// <param name="includeDirectory">Whether a subfolder is entered at all.</param>
    /// <param name="reportInaccessibleDirectory">Told about every folder which could not be read.</param>
    /// <param name="token">Checked before each folder is read; once it is cancelled, the enumeration throws an OperationCanceledException.</param>
    /// <param name="includeWorkTree">Asked for every folder it reads which is a Git work tree, i.e. holds a .git file or folder, the root included: whether its files are returned and its subfolders entered.</param>
    /// <returns>The files, in the order the remarks of this class describe.</returns>
    public static IEnumerable<FileInfo> EnumerateFileEntries(
        string rootPath,
        bool includeSubdirectories,
        bool includeHiddenFilesAndFolders,
        Func<string, bool>? includeHiddenFile = null,
        Func<string, bool>? includeDirectory = null,
        Action<string, Exception>? reportInaccessibleDirectory = null,
        CancellationToken token = default,
        Func<string, bool>? includeWorkTree = null)
    {
        var pendingDirectories = new Stack<string>();
        pendingDirectories.Push(rootPath);

        while (pendingDirectories.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var currentPath = pendingDirectories.Pop();
            FileInfo[] files;
            DirectoryInfo[] subdirectories;
            try
            {
                //
                // Unlike plain paths, the entries carry the attributes the enumeration read anyway,
                // so telling hidden files apart costs no extra call per file on Windows:
                //
                var currentDirectory = new DirectoryInfo(currentPath);
                files = WithUsableNames(currentDirectory.GetFiles(), static path => new FileInfo(path));
                subdirectories = includeSubdirectories ? WithUsableNames(currentDirectory.GetDirectories(), static path => new DirectoryInfo(path)) : [];
            }
            catch (Exception exception)
            {
                reportInaccessibleDirectory?.Invoke(currentPath, exception);
                continue;
            }

            //
            // The entries of the folder were read anyway, so telling a work tree apart costs no extra
            // call, unless its subfolders were not listed:
            //
            if (includeWorkTree is not null && IsWorkTree(currentPath, files, subdirectories, includeSubdirectories) && !includeWorkTree(currentPath))
                continue;

            Array.Sort(files, CompareNames);
            Array.Sort(subdirectories, CompareNames);
            foreach (var file in files)
            {
                if (FileExclusions.IsAlwaysExcludedFile(file.Name))
                    continue;

                if (!includeHiddenFilesAndFolders && IsHiddenFileLeftOut(file, includeHiddenFile))
                    continue;

                yield return file;
            }

            var enteredSubdirectories = new List<string>(subdirectories.Length);
            foreach (var subdirectory in subdirectories)
            {
                if (FileExclusions.IsAlwaysExcludedFolder(subdirectory.Name))
                    continue;

                try
                {
                    if ((subdirectory.Attributes & ALWAYS_SKIPPED_DIRECTORY_ATTRIBUTES) != 0)
                        continue;

                    if (!includeHiddenFilesAndFolders && IsHidden(subdirectory))
                        continue;
                }
                catch (Exception exception)
                {
                    reportInaccessibleDirectory?.Invoke(subdirectory.FullName, exception);
                    continue;
                }

                //
                // Asked last, so that the caller hears only about folders which would have been
                // entered otherwise, e.g., to tell the user which folders a list left out:
                //
                if (includeDirectory is not null && !includeDirectory(subdirectory.FullName))
                    continue;

                enteredSubdirectories.Add(subdirectory.FullName);
            }

            //
            // The stack hands out the last folder first, so the folders go onto it backwards. The
            // callbacks above still heard about them in their order:
            //
            for (var index = enteredSubdirectories.Count - 1; index >= 0; index--)
                pendingDirectories.Push(enteredSubdirectories[index]);
        }
    }

    /// <summary>
    /// Ends the path of an enumerated file or folder where its name ends.
    /// </summary>
    /// <remarks>
    /// Some network file systems, e.g., a SharePoint site opened through WebDAV on Windows, hand the
    /// null character which terminates a name over as part of it. No file system allows that
    /// character in a name, and the Path APIs throw for a path which holds one.
    /// </remarks>
    /// <param name="path">The full path as the enumeration reported it.</param>
    /// <returns>The path without the null character, or null when it names the folder itself, its parent, or nothing: entering one of these would never end.</returns>
    internal static string? CutAtNullCharacter(string path)
    {
        var nullIndex = path.IndexOf('\0');
        if (nullIndex < 0)
            return path;

        var usablePath = path[..nullIndex];
        return Path.GetFileName(usablePath) is "" or "." or ".." ? null : usablePath;
    }

    /// <summary>
    /// Replaces the entries of a folder whose names hold a null character with entries of their
    /// usable paths, and leaves out those which lead back to the folder, cf. CutAtNullCharacter.
    /// </summary>
    /// <remarks>
    /// Done once, right where a folder is read, so that everything after it sees usable names: the
    /// order, the Git work trees, the exclusions, the callbacks, and the entries which the caller
    /// gets. A replaced entry knows nothing of what the enumeration read, so its attributes, its size,
    /// and its time cost one more call each. Only the entries of such a network file system pay that;
    /// for all others, the array stays as it is.
    /// </remarks>
    /// <param name="entries">The entries as the enumeration read them.</param>
    /// <param name="createEntry">Creates the entry of a usable path.</param>
    /// <returns>The entries with usable names.</returns>
    private static TEntry[] WithUsableNames<TEntry>(TEntry[] entries, Func<string, TEntry> createEntry) where TEntry : FileSystemInfo
    {
        if (!Array.Exists(entries, entry => entry.FullName.Contains('\0')))
            return entries;

        var usableEntries = new List<TEntry>(entries.Length);
        foreach (var entry in entries)
        {
            if (CutAtNullCharacter(entry.FullName) is not { } usablePath)
                continue;

            usableEntries.Add(usablePath.Length == entry.FullName.Length ? entry : createEntry(usablePath));
        }

        return [..usableEntries];
    }

    /// <summary>
    /// Whether a path, e.g., one a file system watcher reports, is a hidden file or folder.
    /// </summary>
    /// <remarks>
    /// Once a file or folder is gone, only its name can tell whether it was hidden.
    /// </remarks>
    public static bool IsHiddenPath(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (HasHiddenName(name))
            return true;

        try
        {
            FileSystemInfo entry = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return entry.Exists && entry.Attributes.HasFlag(FileAttributes.Hidden);
        }
        catch
        {
            // The path vanished meanwhile, so its name is all there is to tell:
            return false;
        }
    }

    /// <summary>
    /// Whether a file or folder is hidden. The same rule applies to both.
    /// </summary>
    /// <remarks>
    /// An entry which an enumeration returned answers from what the enumeration read, without
    /// another call.
    /// </remarks>
    public static bool IsHidden(FileSystemInfo entry) => HasHiddenName(entry.Name) || entry.Attributes.HasFlag(FileAttributes.Hidden);

    private static bool HasHiddenName(string name) => name.StartsWith(HIDDEN_NAME_PREFIX);

    private static int CompareNames(FileSystemInfo first, FileSystemInfo second) => string.CompareOrdinal(first.Name, second.Name);

    /// <summary>
    /// Whether a folder is a Git work tree, judged by the entries the enumeration read.
    /// </summary>
    /// <param name="directoryPath">The folder.</param>
    /// <param name="files">Its files.</param>
    /// <param name="subdirectories">Its subfolders, when they were listed.</param>
    /// <param name="subdirectoriesListed">Whether the subfolders were listed; otherwise, the disk is asked for a .git folder.</param>
    /// <returns>True when the folder holds a .git file or folder.</returns>
    private static bool IsWorkTree(string directoryPath, FileInfo[] files, DirectoryInfo[] subdirectories, bool subdirectoriesListed)
    {
        if (files.Any(file => string.Equals(file.Name, GitWorkTree.MARKER_NAME, StringComparison.Ordinal)))
            return true;

        return subdirectoriesListed
            ? subdirectories.Any(subdirectory => string.Equals(subdirectory.Name, GitWorkTree.MARKER_NAME, StringComparison.Ordinal))
            : Directory.Exists(Path.Combine(directoryPath, GitWorkTree.MARKER_NAME));
    }

    private static bool IsHiddenFileLeftOut(FileInfo file, Func<string, bool>? includeHiddenFile)
    {
        try
        {
            if (!IsHidden(file))
                return false;
        }
        catch
        {
            // The file vanished meanwhile. Whoever reads it next finds out and says so:
            return false;
        }

        return includeHiddenFile?.Invoke(file.FullName) is not true;
    }
}