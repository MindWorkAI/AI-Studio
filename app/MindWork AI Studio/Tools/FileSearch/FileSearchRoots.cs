using System.Globalization;

namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Decides which folders a file search looks in, under which labels, and where inside them it may
/// begin.
/// </summary>
/// <remarks>
/// The exclusion list counts for the folders themselves as well: a folder the user chose for a
/// chat is not searched while the list leaves it out. The list may change at any time, so every
/// search asks again.
/// </remarks>
internal static class FileSearchRoots
{
    /// <summary>
    /// The label of the home folder of the user.
    /// </summary>
    public const string HOME_FOLDER_LABEL = "~";

    /// <summary>
    /// Finds the folders to search.
    /// </summary>
    /// <remarks>
    /// The home folder comes first. The folders of the chat follow in their order, each under its
    /// name; when two share a name, the later ones get a number, e.g., "Projects (2)". A folder the
    /// chat names twice is searched once. A folder of the chat which is the home folder itself is
    /// labeled as such, so its path does not show the name of the user.
    /// </remarks>
    /// <param name="homeFolder">The home folder of the user, or null when there is none. The exclusion check needs it even when it is not searched.</param>
    /// <param name="includeHomeFolder">Whether the home folder is searched.</param>
    /// <param name="chatFolderPaths">The full paths of the folders the user chose for the chat.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The folders to search, and the folders of the chat which cannot be searched.</returns>
    public static FileSearchRootSet Resolve(string? homeFolder, bool includeHomeFolder, IReadOnlyList<string> chatFolderPaths, IReadOnlyList<string> exclusions)
    {
        var roots = new List<FileSearchRoot>();
        var missingFolders = new List<string>();
        var excludedFolders = new List<string>();
        var knownPaths = new HashSet<string>(PathTools.COMPARER);
        var usedLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fullHomeFolder = homeFolder is null ? null : NormalizeFolderPath(homeFolder);

        if (includeHomeFolder && fullHomeFolder is not null && Directory.Exists(fullHomeFolder))
        {
            roots.Add(new FileSearchRoot(HOME_FOLDER_LABEL, fullHomeFolder, true));
            knownPaths.Add(fullHomeFolder);
            usedLabels.Add(HOME_FOLDER_LABEL);
        }

        foreach (var chatFolderPath in chatFolderPaths)
        {
            var fullPath = NormalizeFolderPath(chatFolderPath);
            if (fullPath is null)
            {
                missingFolders.Add(chatFolderPath);
                continue;
            }

            if (!knownPaths.Add(fullPath))
                continue;

            if (!Directory.Exists(fullPath))
            {
                missingFolders.Add(chatFolderPath);
                continue;
            }

            if (IsExcludedFolder(fullPath, fullHomeFolder, exclusions))
            {
                excludedFolders.Add(chatFolderPath);
                continue;
            }

            var isHomeFolder = fullHomeFolder is not null && string.Equals(fullPath, fullHomeFolder, PathTools.COMPARISON);
            var label = UniqueLabel(isHomeFolder ? HOME_FOLDER_LABEL : NameOf(fullPath), usedLabels);
            roots.Add(new FileSearchRoot(label, fullPath, isHomeFolder));
        }

        return new FileSearchRootSet(roots, missingFolders, excludedFolders);
    }

    /// <summary>
    /// Whether the exclusion list leaves out a folder which the user chose for the file search.
    /// </summary>
    /// <remarks>
    /// A folder inside the home folder is left out when the list names the folder itself or any
    /// folder between the home folder and it; a folder elsewhere only when the list names the folder
    /// itself. The home folder itself is never left out. The folder is chosen on purpose, so being
    /// hidden does not leave it out.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>Whether the folder is left out.</returns>
    public static bool IsExcludedFolder(string folderPath, string? homeFolder, IReadOnlyList<string> exclusions)
    {
        var fullFolderPath = NormalizeFolderPath(folderPath);
        if (fullFolderPath is null)
            return false;

        var fullHomeFolder = homeFolder is null ? null : NormalizeFolderPath(homeFolder);
        if (fullHomeFolder is null || !PathTools.IsInsideDirectory(fullHomeFolder, fullFolderPath))
            return !string.Equals(fullFolderPath, fullHomeFolder, PathTools.COMPARISON) && FileExclusions.ExcludesFolder(fullFolderPath, exclusions);

        var currentPath = fullHomeFolder;
        foreach (var name in Path.GetRelativePath(fullHomeFolder, fullFolderPath).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            currentPath = Path.Combine(currentPath, name);
            if (FileExclusions.ExcludesFolder(currentPath, exclusions))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Finds the folder a search begins in: the folder to search itself, or a folder inside it
    /// which somebody else named, such as a model.
    /// </summary>
    /// <remarks>
    /// The folder inside has to exist, has to stay inside, cf. PathTools.TryResolveInsideDirectory,
    /// and must be neither hidden nor excluded, nor lie in a hidden or excluded folder: the search
    /// would never enter it otherwise.
    /// </remarks>
    /// <param name="root">The folder to search.</param>
    /// <param name="subfolder">The path of a folder inside it, relative to it; null or empty for the folder itself.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <param name="start">Where the search begins; null when it cannot begin there.</param>
    /// <param name="issue">Why the search cannot begin there; NONE when it can.</param>
    /// <returns>Whether the search can begin there.</returns>
    public static bool TryResolveStart(FileSearchRoot root, string? subfolder, IReadOnlyList<string> exclusions, out FileSearchStart? start, out FileSearchStartIssue issue)
    {
        start = null;
        if (string.IsNullOrEmpty(subfolder))
        {
            start = new FileSearchStart(root, root.FolderPath);
            issue = FileSearchStartIssue.NONE;
            return true;
        }

        if (!PathTools.TryResolveInsideDirectory(root.FolderPath, subfolder, out var folderPath, out _))
        {
            issue = FileSearchStartIssue.INVALID_PATH;
            return false;
        }

        if (!Directory.Exists(folderPath))
        {
            issue = FileSearchStartIssue.NOT_FOUND;
            return false;
        }

        var everyFile = new FolderFileSelection(["*"], exclusions, true, false, int.MaxValue);
        if (everyFile.LeavesOut(root.FolderPath, folderPath))
        {
            issue = FileSearchStartIssue.LEFT_OUT;
            return false;
        }

        start = new FileSearchStart(root, folderPath);
        issue = FileSearchStartIssue.NONE;
        return true;
    }

    /// <summary>
    /// The full path of a folder, without a separator at its end, as AI Studio keeps it.
    /// </summary>
    /// <param name="folderPath">The path of the folder.</param>
    /// <returns>The full path, or null when the path is not fully qualified or invalid.</returns>
    public static string? NormalizeFolderPath(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Path.IsPathFullyQualified(folderPath))
            return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>
    /// The name of a folder, as the user knows it: its own name, or the path of a drive, which has none.
    /// </summary>
    /// <param name="fullPath">The full path of the folder.</param>
    public static string NameOf(string fullPath)
    {
        var name = Path.GetFileName(fullPath);
        if (!string.IsNullOrEmpty(name))
            return name;

        // The root of a drive has no name of its own, e.g., C:\ or /:
        var trimmedPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.IsNullOrEmpty(trimmedPath) ? fullPath : trimmedPath;
    }

    private static string UniqueLabel(string name, HashSet<string> usedLabels)
    {
        if (usedLabels.Add(name))
            return name;

        for (var number = 2;; number++)
        {
            var label = string.Create(CultureInfo.InvariantCulture, $"{name} ({number})");
            if (usedLabels.Add(label))
                return label;
        }
    }
}