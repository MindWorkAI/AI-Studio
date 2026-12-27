namespace AIStudio.Tools;

/// <summary>
/// An entry of a list of folders, together with the folder it names on this computer, see FolderList.Resolve.
/// </summary>
/// <param name="Text">The entry as the list holds it, e.g., ~/Documents or %USERPROFILE%\Documents.</param>
/// <param name="FullPath">The full path of the folder on this computer, or null when the entry names none here.</param>
/// <param name="Issue">Why the entry names no folder here, or NONE when it does.</param>
/// <param name="MissingVariable">For VARIABLE_NOT_SET, the name of the variable which is not set; empty otherwise.</param>
internal sealed record FolderListEntry(string Text, string? FullPath, FolderListEntryIssue Issue, string MissingVariable);