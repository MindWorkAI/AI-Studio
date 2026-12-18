namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileSearch;

/// <summary>
/// The settings of Find Files which decide where it searches.
/// </summary>
/// <param name="SearchScope">Which folders it searches.</param>
/// <param name="Exclusions">The parsed list of files and folders it never finds.</param>
internal sealed record FindFilesSettings(FileSearchScope SearchScope, IReadOnlyList<string> Exclusions)
{
    /// <summary>
    /// Whether the search covers the home folder of the user.
    /// </summary>
    public bool IncludesHomeFolder => this.SearchScope is FileSearchScope.HOME_FOLDER_AND_CHAT_FOLDERS;
}