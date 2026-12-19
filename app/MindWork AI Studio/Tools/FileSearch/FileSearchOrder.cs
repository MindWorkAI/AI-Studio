namespace AIStudio.Tools.FileSearch;

/// <summary>
/// The order in which the file search returns the files it found.
/// </summary>
internal enum FileSearchOrder
{
    /// <summary>
    /// The order of the folders, as DirectoryFileTraversal describes it. The search stops as soon as
    /// it has found what the page needs.
    /// </summary>
    PATH,

    /// <summary>
    /// The files changed last come first. The search goes through every folder, as far as its time
    /// budget lasts.
    /// </summary>
    NEWEST_FIRST
}