using AIStudio.Tools.Rust;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Knows the files which hold no plain text, by their extension.
/// </summary>
/// <remarks>
/// A model asked for a Word document may write its text into a file named report.docx, which no program opens. An unknown
/// extension counts as text, since source code and settings have countless ones; this list holds the common ones which
/// surely are not.
/// </remarks>
internal static class BinaryFiles
{
    private static readonly HashSet<string> EXTENSIONS = new(
        [
            ..FileTypes.OnlyAllowTypes(FileTypes.OFFICE_FILES, FileTypes.DOCUMENT_TEMPLATE, FileTypes.IMAGE, FileTypes.AUDIO, FileTypes.VIDEO, FileTypes.EXECUTABLES, FileTypes.SHORTCUT).Except(["svg"]),

            // Office files AI Studio does not read, and books:
            "doc", "dot", "docm", "dotm", "xlt", "xltx", "xltm", "ppt", "pot", "pps", "pptm", "potm", "ppsx", "ppsm", "ott", "ots", "otp", "odg", "odf", "pages", "numbers", "epub", "mobi", "vsdx",

            // Archives, installers, and packages:
            "zip", "7z", "rar", "tar", "gz", "tgz", "bz2", "xz", "zst", "iso", "dmg", "pkg", "deb", "rpm", "msi", "msix", "appx", "flatpak", "snap", "apk", "ipa", "jar", "war", "nupkg", "vsix", "whl",

            // Programs and libraries:
            "com", "scr", "pif", "cpl", "sys", "dll", "so", "dylib", "class", "pyc", "wasm",

            // Databases, mails of Outlook, fonts, and images AI Studio does not read:
            "db", "sqlite", "sqlite3", "mdb", "accdb", "parquet", "msg", "pst", "ttf", "otf", "woff", "woff2", "ico", "icns", "psd",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a file with this name holds no plain text.
    /// </summary>
    /// <param name="path">The path or the name of the file.</param>
    public static bool IsBinary(string path) => EXTENSIONS.Contains(Path.GetExtension(path).TrimStart('.'));
}