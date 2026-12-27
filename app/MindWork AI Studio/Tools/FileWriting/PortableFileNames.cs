using System.Text;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Checks the names of new files and folders which somebody else chose, such as a model.
/// </summary>
/// <remarks>
/// Every system gets the same rules, those of the strictest one, Windows: files move between computers, by a cloud
/// folder, a USB stick, or a mail, and a name which only one system accepts gets lost on the way. Some of these names do
/// harm on Windows rather than failing there: a colon writes into a hidden stream of another file, NUL and COM1 name
/// devices, and a dot or a space at the end disappears, so that the file written is another one than the name says.
/// </remarks>
internal static class PortableFileNames
{
    /// <summary>
    /// The longest name the common file systems accept, in bytes of UTF-8 on Linux and in UTF-16 code units elsewhere.
    /// </summary>
    private const int MAX_NAME_LENGTH = 255;

    private const string RESERVED_CHARACTERS = "<>:\"/\\|?*";

    //
    // These characters turn the direction of the text behind them around, so that a program shows as a document: the user
    // would confirm another name than the one the file gets. No name needs them, not even in Arabic or Hebrew:
    //
    private const string DIRECTION_OVERRIDES = "\u202a\u202b\u202c\u202d\u202e\u2066\u2067\u2068\u2069";

    //
    // Windows takes the superscript digits for digits here. CONIN$ and CONOUT$ name the console:
    //
    private static readonly HashSet<string> DEVICE_NAMES = new(
        [
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$",
            .."0123456789\u00b9\u00b2\u00b3".SelectMany(digit => new[] { $"COM{digit}", $"LPT{digit}" }),
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether every system accepts a name and means the same file by it.
    /// </summary>
    /// <param name="name">The name of a file or a folder, without its folder.</param>
    public static bool IsPortable(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name[^1] is '.' or ' ' || name.Any(character => char.IsControl(character) || RESERVED_CHARACTERS.Contains(character) || DIRECTION_OVERRIDES.Contains(character)))
            return false;

        // An extension does not help: NUL.txt names the device as well, and so does "NUL .txt":
        return !DEVICE_NAMES.Contains(name.Split('.')[0].TrimEnd(' '));
    }

    /// <summary>
    /// Whether a name leaves AtomicFile room for the name of the temporary file it writes first.
    /// </summary>
    /// <param name="name">The name of a file, without its folder.</param>
    public static bool FitsAtomicWrite(string name) => (OperatingSystem.IsLinux() ? Encoding.UTF8.GetByteCount(name) : name.Length) <= MAX_NAME_LENGTH - AtomicFile.TEMPORARY_SUFFIX_LENGTH;
}