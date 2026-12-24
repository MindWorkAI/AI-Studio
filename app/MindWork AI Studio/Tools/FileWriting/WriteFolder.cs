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
    /// Finds the folder which counts while the settings name none.
    /// </summary>
    /// <remarks>
    /// The system names the documents folder, since it may have another name or lie elsewhere, e.g., in OneDrive or, on
    /// Linux, wherever user-dirs.dirs says.
    /// </remarks>
    /// <param name="linuxPackageType">How AI Studio was packaged.</param>
    public static DefaultWriteFolder FindDefault(LinuxPackageType linuxPackageType) =>
        FindDefault(linuxPackageType, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify));

    /// <summary>
    /// Finds the folder which counts while the settings name none, inside the given documents folder.
    /// </summary>
    /// <remarks>
    /// A Flatpak may only read the home folder. Its manifest asks for the right to write into this one folder, which
    /// Flatpak then creates before AI Studio starts. An older manifest does not ask for it, and users and organizations may
    /// take the right away. So there, the folder counts only when it exists and a file can be created in it. Whether the
    /// documents folder could be written into says nothing: inside the sandbox, it may be a stand-in which is gone once
    /// AI Studio stops, along with the files in it.
    /// </remarks>
    /// <param name="linuxPackageType">How AI Studio was packaged.</param>
    /// <param name="documentsFolder">The documents folder of the user; empty when the system names none.</param>
    internal static DefaultWriteFolder FindDefault(LinuxPackageType linuxPackageType, string documentsFolder)
    {
        if (string.IsNullOrWhiteSpace(documentsFolder))
            return new(null, linuxPackageType);

        var path = Path.Combine(documentsFolder, DEFAULT_NAME);
        return new(linuxPackageType is LinuxPackageType.FLATPAK && !CanCreateFileIn(path) ? null : path, linuxPackageType);
    }

    /// <summary>
    /// Finds out whether AI Studio may create files in a folder, by creating one which is deleted right away.
    /// </summary>
    private static bool CanCreateFileIn(string folderPath)
    {
        try
        {
            using var file = new FileStream(Path.Combine(folderPath, $".write-test-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Finds the write folder on this computer.
    /// </summary>
    /// <param name="configuredEntry">The entry of the settings, with its placeholders, see FolderList; null or empty for the default.</param>
    /// <param name="defaultPath">The path of the default folder, see FindDefault.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <returns>The folder; null when the settings name none and there is no default.</returns>
    public static FolderListEntry? Resolve(string? configuredEntry, string? defaultPath, string? homeFolder)
    {
        if (FolderList.Parse(configuredEntry).FirstOrDefault() is { } entry)
            return FolderList.Resolve(entry, homeFolder);

        return defaultPath is null ? null : FolderList.Resolve(defaultPath, homeFolder);
    }
}