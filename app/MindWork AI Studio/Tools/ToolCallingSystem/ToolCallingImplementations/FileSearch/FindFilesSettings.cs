namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileSearch;

/// <summary>
/// The settings of Find Files which decide where it searches.
/// </summary>
/// <param name="SearchScope">Which folders it searches.</param>
/// <param name="FixedFolders">The entries of the fixed folders which every chat searches, with their placeholders, see FolderList; none when only the folders of the chat are searched.</param>
/// <param name="Exclusions">The parsed list of files and folders it never finds.</param>
internal sealed record FindFilesSettings(FileSearchScope SearchScope, IReadOnlyList<string> FixedFolders, IReadOnlyList<string> Exclusions)
{
    /// <summary>
    /// Whether the home folder of the user is the one and only fixed folder, as by default.
    /// </summary>
    public bool SearchesOnlyTheHomeFolder => this.FixedFolders is [FolderList.HOME_FOLDER];
}