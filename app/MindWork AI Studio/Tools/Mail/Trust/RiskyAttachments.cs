using System.Collections.Frozen;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Knows the types of files which do something by themselves once somebody opens them.
/// </summary>
public static class RiskyAttachments
{
    private static readonly FrozenSet<string> EXTENSIONS = new[]
    {
        // Programs and installers:
        "app", "appimage", "appx", "apk", "bat", "cmd", "com", "command", "cpl", "deb", "dll", "dmg", "exe", "gadget", "jar", "msi", "msix", "msp", "pif", "pkg", "rpm", "scr",

        // Scripts and what starts one:
        "chm", "desktop", "hta", "inf", "js", "jse", "lnk", "ps1", "psm1", "reg", "sct", "sh", "url", "vb", "vbe", "vbs", "webloc", "ws", "wsc", "wsf", "wsh",

        // Office documents with macros, and add-ins:
        "docm", "dotm", "iqy", "potm", "ppam", "ppsm", "pptm", "sldm", "slk", "xla", "xlam", "xll", "xlsb", "xlsm", "xltm",

        // Images of a whole drive, which hide from the system that their content came from the Internet:
        "img", "iso", "vhd", "vhdx",

        // Pages which show a form for a password without any link in the mail:
        "htm", "html", "mht", "mhtml", "shtml", "svg", "xhtml",

        // Notes which carry any other file inside:
        "one", "onepkg",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a file can do something by itself once somebody opens it.
    /// </summary>
    /// <param name="fileName">The name of the file. Only its last extension counts, as for the system.</param>
    public static bool Contains(string fileName) => EXTENSIONS.Contains(Path.GetExtension(fileName.TrimEnd('.', ' ')).TrimStart('.'));
}