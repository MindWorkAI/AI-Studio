using AIStudio.Settings;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// The folders no model writes into, whatever folder the user chose for a chat.
/// </summary>
/// <remarks>
/// These are the folders of AI Studio itself, where a file could change its settings or bring a plugin along, the folders
/// of the operating system, and those whose files the system starts by itself. The rights of the user keep most of them
/// closed anyway, but not those of AI Studio, nor any of them for somebody who works as an administrator.<br/><br/>
/// Work which runs out of sight, such as an agent, may have a folder of its own among those of AI Studio, see
/// FileWriteScope.OwnFolder. It is the only exception, and for this work alone.
/// </remarks>
internal static class ProtectedFolders
{
    private static readonly string[] UNIX_SYSTEM_FOLDERS = ["/bin", "/boot", "/dev", "/etc", "/lib", "/lib64", "/proc", "/sbin", "/sys", "/usr"];

    private static readonly string[] MACOS_SYSTEM_FOLDERS = ["/System", "/Library"];

    private static readonly Environment.SpecialFolder[] WINDOWS_SYSTEM_FOLDERS =
    [
        Environment.SpecialFolder.Windows,
        Environment.SpecialFolder.ProgramFiles,
        Environment.SpecialFolder.ProgramFilesX86,
        Environment.SpecialFolder.CommonApplicationData,
        Environment.SpecialFolder.Startup,
    ];

    /// <summary>
    /// Whether a path lies in a folder no model writes into.
    /// </summary>
    /// <param name="physicalPath">The full path with its links resolved, see PathTools.ResolveLinks.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="ownFolder">The folder which AI Studio keeps for the files of the work that writes; null when there is none.</param>
    public static bool Contain(string physicalPath, string? homeFolder, string? ownFolder = null) =>
        Contain(physicalPath, SystemFolders(homeFolder)) ||
        (Contain(physicalPath, [SettingsManager.DataDirectory, SettingsManager.ConfigDirectory]) && !LiesInOwnFolder(physicalPath, ownFolder));

    /// <summary>
    /// Whether a path lies in one of the given folders.
    /// </summary>
    /// <remarks>
    /// Ignores case on every system: macOS usually does so as well, and there, library would open Library.
    /// </remarks>
    /// <param name="physicalPath">The full path with its links resolved.</param>
    /// <param name="folders">The folders; those which are null or empty do not count.</param>
    internal static bool Contain(string physicalPath, IEnumerable<string?> folders) => folders
        .Where(folder => !string.IsNullOrWhiteSpace(folder))
        .Select(folder => Path.TrimEndingDirectorySeparator(PathTools.ResolveLinks(folder!)))
        .Any(folder => physicalPath.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (physicalPath.Length == folder.Length || physicalPath[folder.Length] == Path.DirectorySeparatorChar));

    /// <summary>
    /// Whether a path lies in the folder which AI Studio keeps for the files of the work that writes.
    /// </summary>
    /// <remarks>
    /// Only the links which lead to the data folder are followed. Were the folder itself, or one it lies in, a link to
    /// another folder of AI Studio, such as that of the plugins, following it would open that one.
    /// </remarks>
    private static bool LiesInOwnFolder(string physicalPath, string? ownFolder)
    {
        if (ownFolder is null || SettingsManager.DataDirectory is not { Length: > 0 } dataDirectory || !PathTools.IsInsideDirectory(dataDirectory, ownFolder))
            return false;

        var physicalFolder = Path.Join(PathTools.ResolveLinks(dataDirectory), Path.GetRelativePath(dataDirectory, ownFolder));
        return PathTools.IsInsideDirectory(physicalFolder, physicalPath);
    }

    private static IEnumerable<string> SystemFolders(string? homeFolder)
    {
        if (OperatingSystem.IsWindows())
            return WINDOWS_SYSTEM_FOLDERS.Select(Environment.GetFolderPath);

        if (!OperatingSystem.IsMacOS())
            return UNIX_SYSTEM_FOLDERS;

        // macOS starts what lies in the last one when the user logs in; elsewhere, such folders are hidden:
        return homeFolder is null ? [..UNIX_SYSTEM_FOLDERS, ..MACOS_SYSTEM_FOLDERS] : [..UNIX_SYSTEM_FOLDERS, ..MACOS_SYSTEM_FOLDERS, Path.Combine(homeFolder, "Library", "LaunchAgents")];
    }
}