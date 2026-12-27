namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Knows the files which a system runs instead of showing them when somebody opens them by a double click.
/// </summary>
/// <remarks>
/// A model which read something malicious may try to leave such a file behind and wait for the user to open it. The list
/// holds the kinds of files which are text, since the tools write nothing else of this sort, and which exist to be run.
/// Source code which merely can be run, such as .py or .js, is not among them: writing it is an everyday task. The same
/// list counts on every system, since files move between computers.
/// </remarks>
internal static class LaunchableFiles
{
    private static readonly HashSet<string> EXTENSIONS = new(StringComparer.OrdinalIgnoreCase)
    {
        // Windows:
        ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".jse", ".wsf", ".wsh", ".wsc", ".sct", ".hta", ".reg", ".inf", ".scf", ".url", ".lnk", ".msc", ".settingcontent-ms", ".library-ms", ".search-ms", ".appref-ms", ".application",

        // macOS:
        ".command", ".tool", ".terminal", ".inetloc", ".fileloc", ".webloc", ".afploc", ".ftploc", ".mobileconfig", ".applescript", ".workflow",

        // Linux:
        ".desktop", ".run",
    };

    /// <summary>
    /// Whether a system runs a file with this name when somebody opens it.
    /// </summary>
    /// <param name="path">The path or the name of the file.</param>
    public static bool IsLaunchable(string path) => EXTENSIONS.Contains(Path.GetExtension(path));
}