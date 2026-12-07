namespace AIStudio.Tools;

/// <summary>
/// Compares paths of files by the files they name, as the file system of this computer tells them apart.
/// </summary>
/// <remarks>
/// Windows does not tell the case of letters apart, Linux and macOS do, see PathTools.COMPARISON. A fully qualified
/// path counts in its normalized form, e.g., with "..", doubled separators, or forward slashes on Windows resolved,
/// so that the path a configuration plugin states names the same file as the one a file dialog returned. Other paths,
/// e.g., relative ones, count as they are.
/// </remarks>
public sealed class FilePathComparer : IEqualityComparer<string?>
{
    /// <summary>
    /// The one comparer, since it keeps no state.
    /// </summary>
    public static readonly FilePathComparer INSTANCE = new();

    private FilePathComparer()
    {
    }

    #region Implementation of IEqualityComparer<string?>

    /// <inheritdoc />
    public bool Equals(string? x, string? y) => string.Equals(NormalizedOf(x), NormalizedOf(y), PathTools.COMPARISON);

    /// <inheritdoc />
    public int GetHashCode(string? path) => NormalizedOf(path) is { } normalized ? PathTools.COMPARER.GetHashCode(normalized) : 0;

    #endregion

    private static string? NormalizedOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return path;

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}