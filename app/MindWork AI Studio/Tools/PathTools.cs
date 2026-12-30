namespace AIStudio.Tools;

/// <summary>
/// Shared rules for comparing and resolving file system paths.
/// </summary>
public static class PathTools
{
    /// <summary>
    /// How to compare file system paths: Windows treats them case-insensitively, Linux and
    /// macOS do not. There, two files may differ in casing alone.
    /// </summary>
    public static readonly StringComparison COMPARISON = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// The comparer matching COMPARISON, for path-keyed lookups.
    /// </summary>
    public static readonly StringComparer COMPARER = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    /// Determines whether a path lies below the given directory.
    /// </summary>
    /// <remarks>
    /// The directory itself does not count as lying below itself. A path which cannot be resolved
    /// counts as lying elsewhere.
    /// </remarks>
    /// <param name="directory">The directory.</param>
    /// <param name="path">The path to check.</param>
    /// <returns>Whether the path lies below the directory.</returns>
    public static bool IsInsideDirectory(string directory, string path)
    {
        try
        {
            var fullDirectory = Path.GetFullPath(directory);
            var directoryPrefix = fullDirectory.EndsWith(Path.DirectorySeparatorChar)
                ? fullDirectory
                : fullDirectory + Path.DirectorySeparatorChar;

            return Path.GetFullPath(path).StartsWith(directoryPrefix, COMPARISON);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// Resolves a path which somebody else wrote, such as a model, relative to a directory, and
    /// checks that it stays inside that directory.
    /// </summary>
    /// <remarks>
    /// Both kinds of slashes separate folders. The path is refused when it is absolute, contains a
    /// '..' segment, begins with '~', or when it or a link along it leads outside of the directory.
    /// The text alone is checked first, and the resolved path afterward, so that a rule of the
    /// operating system which changes a name while resolving it, such as Windows dropping trailing
    /// dots, cannot lead outside either. Whether the path exists is left to the caller: the links are
    /// checked as far as the path exists. An empty path names the directory itself.
    /// </remarks>
    /// <param name="rootDirectory">The directory the path is relative to.</param>
    /// <param name="relativePath">The path relative to the directory.</param>
    /// <param name="fullPath">The full path; empty when the path is refused.</param>
    /// <param name="issue">Why the path is refused; NONE when it is not.</param>
    /// <returns>Whether the path lies inside the directory.</returns>
    public static bool TryResolveInsideDirectory(string rootDirectory, string relativePath, out string fullPath, out RelativePathIssue issue)
    {
        fullPath = string.Empty;
        issue = CheckRelativePathText(relativePath);
        if (issue is not RelativePathIssue.NONE)
            return false;

        string fullRoot;
        string candidatePath;
        try
        {
            fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));
            candidatePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(fullRoot, NormalizeSeparators(relativePath))));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            issue = RelativePathIssue.INVALID;
            return false;
        }

        if (!string.Equals(candidatePath, fullRoot, COMPARISON) && !IsInsideDirectory(fullRoot, candidatePath))
        {
            issue = RelativePathIssue.LEADS_OUTSIDE;
            return false;
        }

        try
        {
            if (!LinksStayInsideDirectory(fullRoot, candidatePath))
            {
                issue = RelativePathIssue.LEADS_OUTSIDE;
                return false;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            issue = RelativePathIssue.INVALID;
            return false;
        }

        fullPath = candidatePath;
        return true;
    }

    /// <summary>
    /// Whether no link along a path leads out of a directory.
    /// </summary>
    /// <remarks>
    /// Each file and folder between the directory and the path counts: a symbolic link, and on
    /// Windows a junction as well, whose final target lies elsewhere leads out, even when the target
    /// does not exist. The check ends at the first segment which does not exist, since nothing below
    /// it can be a link. The directory itself and its parent folders are not checked.
    /// </remarks>
    /// <param name="rootDirectory">The directory.</param>
    /// <param name="path">The path inside the directory.</param>
    /// <returns>Whether every link along the path leads to a place inside the directory.</returns>
    /// <exception cref="IOException">When a link cannot be followed, e.g., because links form a cycle.</exception>
    public static bool LinksStayInsideDirectory(string rootDirectory, string path)
    {
        var relativePath = Path.GetRelativePath(rootDirectory, path);
        var currentPath = Path.GetFullPath(rootDirectory);
        foreach (var segment in relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            currentPath = Path.Combine(currentPath, segment);
            FileSystemInfo pathInfo = Directory.Exists(currentPath) ? new DirectoryInfo(currentPath) : new FileInfo(currentPath);
            if (pathInfo.LinkTarget is null)
            {
                if (!pathInfo.Exists)
                    break;

                continue;
            }

            var finalTarget = pathInfo.ResolveLinkTarget(true);
            if (finalTarget is not null && !IsInsideDirectory(rootDirectory, finalTarget.FullName))
                return false;
        }

        return true;
    }

    /// <summary>
    /// How many links ResolveLinks follows along one path before it gives up, as Linux does.
    /// </summary>
    private const int MAX_FOLLOWED_LINKS = 40;

    /// <summary>
    /// Follows every link along a path to the place it leads to.
    /// </summary>
    /// <remarks>
    /// A symbolic link, and on Windows a junction as well, may stand anywhere along a path, also in a folder of the
    /// system, such as /var on macOS, which leads to /private/var. Two paths to the same file therefore compare equal
    /// only once both are resolved. Each link is replaced by its target, and the links along that target are followed
    /// as well. The part of the path which does not exist stays as it is, since nothing there can be a link. A path
    /// which cannot be resolved, e.g., because its links form a cycle or a folder cannot be read, comes back as a full
    /// path with its links left in place.
    /// </remarks>
    /// <param name="path">The path.</param>
    /// <returns>The full path with every link along it resolved.</returns>
    public static string ResolveLinks(string path)
    {
        var fullPath = Path.GetFullPath(path);
        try
        {
            var resolvedPath = Path.GetPathRoot(fullPath) ?? string.Empty;
            var segments = SegmentsOf(fullPath[resolvedPath.Length..]);
            var followedLinks = 0;
            for (var index = 0; index < segments.Count; index++)
            {
                var currentPath = Path.Combine(resolvedPath, segments[index]);
                FileSystemInfo pathInfo = Directory.Exists(currentPath) ? new DirectoryInfo(currentPath) : new FileInfo(currentPath);
                if (pathInfo.LinkTarget is not { } linkTarget)
                {
                    resolvedPath = currentPath;
                    if (pathInfo.Exists)
                        continue;

                    // Nothing below a path which does not exist can be a link:
                    return segments.Count > index + 1 ? Path.Combine([resolvedPath, ..segments.Skip(index + 1)]) : resolvedPath;
                }

                if (++followedLinks > MAX_FOLLOWED_LINKS)
                    return fullPath;

                //
                // The target may be relative to the folder of the link, and links may stand along it as
                // well, so the walk starts over at its root with the rest of the path behind it:
                //
                var targetPath = Path.GetFullPath(linkTarget, resolvedPath);
                resolvedPath = Path.GetPathRoot(targetPath) ?? string.Empty;
                segments = [..SegmentsOf(targetPath[resolvedPath.Length..]), ..segments.Skip(index + 1)];
                index = -1;
            }

            return resolvedPath;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return fullPath;
        }

        static List<string> SegmentsOf(string relativePath) => [..relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>
    /// Finds the place where a file dialog opens for a path which may no longer exist.
    /// </summary>
    /// <remarks>
    /// Given a file or a folder which was moved or renamed, the native dialog cannot open its place
    /// and falls back to wherever it was used last. The nearest folder which still exists is the
    /// better start: the file or the folder was moved from there, so its new place is often close by.
    /// A relative path, or a path of another operating system, e.g. from a backup, has no such folder.
    /// </remarks>
    /// <param name="path">The file or the folder the dialog should open at.</param>
    /// <returns>The path itself when it exists, else its nearest parent folder which exists, or null when there is none.</returns>
    public static string? FindNearestExistingPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return null;

        if (File.Exists(path) || Directory.Exists(path))
            return path;

        for (var directory = Path.GetDirectoryName(path); !string.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
            if (Directory.Exists(directory))
                return directory;

        return null;
    }

    /// <summary>
    /// Finds out what lies at a path: a file, a folder, or nothing, and then whether its folder is still there.
    /// </summary>
    /// <remarks>
    /// On a network share which does not answer, this takes until the timeout of the share, so never
    /// ask on the UI thread. A place which AI Studio may not look into counts as missing, since the
    /// system does not tell the difference.
    /// </remarks>
    /// <param name="path">The full path of the file or the folder.</param>
    /// <returns>What lies there, never UNKNOWN.</returns>
    public static PathTarget FindTarget(string path)
    {
        if (File.Exists(path))
            return PathTarget.FILE;

        if (Directory.Exists(path))
            return PathTarget.FOLDER;

        // Without the trailing separator, since the folder of 'projects/' would else be 'projects' itself:
        return Directory.Exists(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)))
            ? PathTarget.MISSING_IN_FOLDER
            : PathTarget.MISSING;
    }

    /// <summary>
    /// What the text of a relative path alone reveals about it.
    /// </summary>
    private static RelativePathIssue CheckRelativePathText(string relativePath)
    {
        var normalizedPath = NormalizeSeparators(relativePath);
        if (Path.IsPathRooted(normalizedPath))
            return RelativePathIssue.ABSOLUTE_PATH;

        var segments = normalizedPath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > 0 && segments[0].StartsWith('~'))
            return RelativePathIssue.HOME_FOLDER_SHORTCUT;

        return segments.Any(segment => segment == "..") ? RelativePathIssue.PARENT_FOLDER_SEGMENT : RelativePathIssue.NONE;
    }

    private static string NormalizeSeparators(string path) => path
        .Replace('/', Path.DirectorySeparatorChar)
        .Replace('\\', Path.DirectorySeparatorChar);
}