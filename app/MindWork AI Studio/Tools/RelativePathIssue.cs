namespace AIStudio.Tools;

/// <summary>
/// Why PathTools.TryResolveInsideDirectory refused a relative path.
/// </summary>
public enum RelativePathIssue
{
    /// <summary>
    /// The path lies inside the directory.
    /// </summary>
    NONE,

    /// <summary>
    /// The path is absolute, e.g., /etc or C:\Windows, instead of relative to the directory.
    /// </summary>
    ABSOLUTE_PATH,

    /// <summary>
    /// The path contains a '..' segment, which climbs out of the folder it stands in.
    /// </summary>
    PARENT_FOLDER_SEGMENT,

    /// <summary>
    /// The path begins with '~', which a shell turns into a home folder.
    /// </summary>
    HOME_FOLDER_SHORTCUT,

    /// <summary>
    /// The path, or a link along it, leads outside of the directory.
    /// </summary>
    LEADS_OUTSIDE,

    /// <summary>
    /// The path cannot be resolved, e.g., because it contains a character no path may contain, or
    /// because a link along it cannot be followed.
    /// </summary>
    INVALID
}