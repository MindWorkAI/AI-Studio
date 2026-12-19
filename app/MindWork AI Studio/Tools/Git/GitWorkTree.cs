using System.Text;

namespace AIStudio.Tools.Git;

/// <summary>
/// Reads which branch a Git work tree has checked out, without running Git.
/// </summary>
/// <remarks>
/// Git need not be installed for AI Studio to notice a branch, and starting a process for every
/// repository in a large folder would cost more than reading two small files. A work tree has a
/// .git entry: a folder for an ordinary repository, or a file which names the folder elsewhere,
/// "gitdir: …", for a linked work tree or a submodule. That folder holds HEAD, whose line
/// "ref: refs/heads/…" names the branch, and index.lock while a Git command changes the work tree.
///
/// Git stores the names of branches as bytes and writes them in UTF-8. A name which is no valid
/// UTF-8 counts as unreadable rather than being guessed. Names are compared in Unicode normalization
/// form C, since macOS hands out file names, and thus the names of branches, decomposed as well.
/// </remarks>
public static class GitWorkTree
{
    /// <summary>
    /// The name of the entry which makes a folder a Git work tree.
    /// </summary>
    public const string MARKER_NAME = ".git";

    private const string GIT_DIRECTORY_PREFIX = "gitdir:";

    private const string BRANCH_REF_PREFIX = "ref: refs/heads/";

    private const string HEAD_FILE_NAME = "HEAD";

    private const string INDEX_LOCK_FILE_NAME = "index.lock";

    /// <summary>
    /// HEAD and a .git file hold one short line. Anything larger is no file Git wrote.
    /// </summary>
    private const int MAX_FILE_BYTES = 4096;

    /// <summary>
    /// Reads the state of the work tree in the given folder.
    /// </summary>
    /// <param name="workTreePath">The folder which may hold a .git entry.</param>
    /// <returns>The state, or null when the folder is no Git work tree, or its .git file names no folder.</returns>
    public static GitWorkTreeState? TryRead(string workTreePath)
    {
        try
        {
            var fullPath = Path.GetFullPath(workTreePath);
            var markerPath = Path.Combine(fullPath, MARKER_NAME);
            string gitDirectory;
            if (Directory.Exists(markerPath))
                gitDirectory = markerPath;
            else if (File.Exists(markerPath) && ReadGitDirectoryFromFile(markerPath) is { } linkedGitDirectory)
                gitDirectory = linkedGitDirectory;
            else
                return null;

            return new GitWorkTreeState(
                fullPath,
                gitDirectory,
                ReadBranch(Path.Combine(gitDirectory, HEAD_FILE_NAME)),
                File.Exists(Path.Combine(gitDirectory, INDEX_LOCK_FILE_NAME)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds the Git work tree which holds the given folder, the folder itself included.
    /// </summary>
    /// <remarks>
    /// Of nested work trees, such as a submodule inside its repository, the innermost one holds the
    /// folder: its files are what the folder shows.
    /// </remarks>
    /// <param name="path">The folder.</param>
    /// <returns>The state of the work tree, or null when no folder from the given one up to the root of its drive is a Git work tree.</returns>
    public static GitWorkTreeState? FindContaining(string path)
    {
        DirectoryInfo? directory;
        try
        {
            directory = new DirectoryInfo(Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        for (; directory is not null; directory = directory.Parent)
            if (TryRead(directory.FullName) is { } state)
                return state;

        return null;
    }

    /// <summary>
    /// Reads the folder a .git file names, e.g. "gitdir: ../.git/worktrees/feature".
    /// </summary>
    /// <remarks>
    /// Git writes a relative path relative to the folder which holds the .git file.
    /// </remarks>
    /// <param name="markerPath">The path of the .git file.</param>
    /// <returns>The full path of the folder, or null when the file names none.</returns>
    private static string? ReadGitDirectoryFromFile(string markerPath)
    {
        var line = ReadFirstLine(markerPath);
        if (line is null || !line.StartsWith(GIT_DIRECTORY_PREFIX, StringComparison.Ordinal))
            return null;

        var gitDirectory = line[GIT_DIRECTORY_PREFIX.Length..].Trim();
        if (gitDirectory.Length == 0)
            return null;

        var workTreePath = Path.GetDirectoryName(markerPath)!;
        return Path.GetFullPath(Path.IsPathRooted(gitDirectory) ? gitDirectory : Path.Combine(workTreePath, gitDirectory));
    }

    /// <summary>
    /// Reads the checked out branch from HEAD.
    /// </summary>
    /// <param name="headPath">The path of HEAD.</param>
    /// <returns>The name of the branch, or null when HEAD names none or cannot be read.</returns>
    private static string? ReadBranch(string headPath)
    {
        var line = ReadFirstLine(headPath);
        if (line is null || !line.StartsWith(BRANCH_REF_PREFIX, StringComparison.Ordinal))
            return null;

        var branch = line[BRANCH_REF_PREFIX.Length..].TrimEnd();
        return branch.Length == 0 ? null : branch.Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Reads the first line of a small file Git wrote.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The first line, or null when the file is missing, too large, no valid UTF-8, or cannot be read.</returns>
    private static string? ReadFirstLine(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > MAX_FILE_BYTES)
                return null;

            var text = ByteOrderMark.STRICT_UTF8_WITHOUT_MARK.GetString(File.ReadAllBytes(path));
            var lineEnd = text.IndexOfAny(['\r', '\n']);
            return lineEnd < 0 ? text : text[..lineEnd];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return null;
        }
    }
}