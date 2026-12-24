using AIStudio.Tools.Rust;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// The folder of the settings into which the AI writes files in every chat.
/// </summary>
internal static class WriteFolder
{
    /// <summary>
    /// The name of the default folder, inside the documents folder of the user.
    /// </summary>
    public const string DEFAULT_NAME = "AI Studio";

    /// <summary>
    /// The full path of the folder which counts while the settings name none.
    /// </summary>
    /// <remarks>
    /// The system names the documents folder, since it may have another name or lie elsewhere, e.g., in OneDrive or, on
    /// Linux, wherever user-dirs.dirs says. A Flatpak may only read the home folder, so AI Studio suggests no folder
    /// there: the user chooses one through the folder dialog, which grants the right to write into it.
    /// </remarks>
    /// <param name="linuxPackageType">How AI Studio was packaged.</param>
    /// <returns>The path; null when there is no such folder.</returns>
    public static string? DefaultPath(LinuxPackageType linuxPackageType)
    {
        if (linuxPackageType is LinuxPackageType.FLATPAK)
            return null;

        var documentsFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
        return string.IsNullOrWhiteSpace(documentsFolder) ? null : Path.Combine(documentsFolder, DEFAULT_NAME);
    }

    /// <summary>
    /// Finds the write folder on this computer.
    /// </summary>
    /// <param name="configuredEntry">The entry of the settings, with its placeholders, see FolderList; null or empty for the default.</param>
    /// <param name="defaultPath">The path of the default folder, see DefaultPath.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <returns>The folder; null when the settings name none and there is no default.</returns>
    public static FolderListEntry? Resolve(string? configuredEntry, string? defaultPath, string? homeFolder)
    {
        if (FolderList.Parse(configuredEntry).FirstOrDefault() is { } entry)
            return FolderList.Resolve(entry, homeFolder);

        return defaultPath is null ? null : FolderList.Resolve(defaultPath, homeFolder);
    }
}