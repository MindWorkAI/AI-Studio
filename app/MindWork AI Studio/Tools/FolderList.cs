using System.Text.RegularExpressions;

using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools;

/// <summary>
/// Reads lists of folders as settings keep them, e.g., the fixed folders of the file search.
/// </summary>
/// <remarks>
/// A list is one text with its folders separated by semicolons, like the variable PATH of Windows, so that an
/// organization writes it into a configuration plugin as easily as the user picks its folders in a dialog. Each
/// entry names a folder by its full path or starts with a placeholder, which AI Studio resolves on each computer
/// for the user who runs it:
/// - ~ stands for the home folder of the user, and ~/Documents for a folder inside it;
/// - %NAME% stands for the value of the environment variable NAME, e.g., %USERPROFILE%\Documents, written so on
///   every system.<br/><br/>
/// An entry is checked without regard to the system AI Studio runs on, since an organization may write one list
/// for all of its computers: C:\Data is a valid entry on a Mac as well, where it names no folder of that computer,
/// see Resolve. A relative entry, by contrast, would depend on where AI Studio happens to run, so it is valid
/// nowhere.
/// </remarks>
internal static partial class FolderList
{
    /// <summary>
    /// The placeholder for the home folder of the user, alone or in front of a folder inside it.
    /// </summary>
    public const string HOME_FOLDER = "~";

    /// <summary>
    /// What AI Studio joins entries with when it writes a list, e.g., after an edit in the folder list editor.
    /// </summary>
    public const string ENTRY_SEPARATOR = "; ";

    private static readonly char[] SEPARATORS = [';', '\r', '\n'];

    private static readonly char[] DIRECTORY_SEPARATORS = ['/', '\\'];

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FolderList).Namespace, nameof(FolderList));

    /// <summary>
    /// The home folder of the user, or null when the system names none.
    /// </summary>
    public static string? HomeFolder
    {
        get
        {
            var homeFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return string.IsNullOrWhiteSpace(homeFolder) ? null : homeFolder;
        }
    }

    /// <summary>
    /// Splits a list into its entries. Empty lines and empty entries are allowed and dropped, and so is an entry
    /// which repeats one before it.
    /// </summary>
    public static string[] Parse(string? text) => (text ?? string.Empty)
        .Split(SEPARATORS, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    /// <summary>
    /// Writes entries as one list.
    /// </summary>
    public static string Join(IEnumerable<string> entries) => string.Join(ENTRY_SEPARATOR, entries);

    /// <summary>
    /// Checks every entry of a list, see IsValidEntry.
    /// </summary>
    /// <returns>What is wrong with the first invalid entry, or null when every entry is valid.</returns>
    public static string? Validate(string? text)
    {
        foreach (var entry in Parse(text))
        {
            if (!IsValidEntry(entry))
                return string.Format(TB("'{0}' names no folder by its full path, such as C:\\Data or /Users/Shared, and starts with no placeholder, such as ~ or %USERPROFILE%."), entry);
        }

        return null;
    }

    /// <summary>
    /// Checks the value of a setting which holds one folder instead of a list, see ToolSettingsFieldDefinition.IsFolder.
    /// </summary>
    /// <returns>What is wrong with it, or null when it names one folder or none.</returns>
    public static string? ValidateSingle(string? text) => Parse(text).Length > 1 ? TB("It holds several folders, but may hold only one.") : Validate(text);

    /// <summary>
    /// Whether an entry names its folder by a full path of any system or starts with a placeholder.
    /// </summary>
    public static bool IsValidEntry(string entry) => !entry.Any(char.IsControl) && (IsHomeFolderEntry(entry) || StartsWithVariable(entry) || IsFullPathOfAnySystem(entry));

    /// <summary>
    /// Whether an entry holds a placeholder, so that the folder it names on this computer reads differently.
    /// </summary>
    public static bool HasPlaceholder(string entry) => IsHomeFolderEntry(entry) || VariablePattern().IsMatch(entry);

    /// <summary>
    /// Finds the folders a list names on this computer.
    /// </summary>
    /// <param name="entries">The entries, see Parse.</param>
    /// <param name="homeFolder">The home folder of the user, see HomeFolder; null when the system names none.</param>
    /// <returns>One resolved entry per entry, in the same order.</returns>
    public static IReadOnlyList<FolderListEntry> Resolve(IEnumerable<string> entries, string? homeFolder) => entries.Select(entry => Resolve(entry, homeFolder)).ToList();

    /// <summary>
    /// Finds the folder an entry names on this computer.
    /// </summary>
    /// <remarks>
    /// Whether the folder exists is left to the caller: a folder on a network drive may take long to answer, and
    /// one which is missing right now may be back later.
    /// </remarks>
    /// <param name="entry">The entry.</param>
    /// <param name="homeFolder">The home folder of the user, see HomeFolder; null when the system names none.</param>
    /// <returns>The entry with its folder, or with the reason it names none here.</returns>
    public static FolderListEntry Resolve(string entry, string? homeFolder)
    {
        if (!IsValidEntry(entry))
            return new(entry, null, FolderListEntryIssue.NO_FULL_PATH, string.Empty);

        var isHomeFolderEntry = IsHomeFolderEntry(entry);
        var rest = isHomeFolderEntry ? entry[HOME_FOLDER.Length..].TrimStart(DIRECTORY_SEPARATORS) : entry;
        if (!TryExpandVariables(rest, out var path, out var missingVariable))
            return new(entry, null, FolderListEntryIssue.VARIABLE_NOT_SET, missingVariable);

        if (isHomeFolderEntry)
        {
            if (string.IsNullOrWhiteSpace(homeFolder))
                return new(entry, null, FolderListEntryIssue.NO_HOME_FOLDER, string.Empty);

            path = path.Length == 0 ? homeFolder : Path.Combine(homeFolder, path);
        }

        if (!Path.IsPathFullyQualified(path))
            return new(entry, null, FolderListEntryIssue.NO_PATH_OF_THIS_SYSTEM, string.Empty);

        try
        {
            return new(entry, Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), FolderListEntryIssue.NONE, string.Empty);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new(entry, null, FolderListEntryIssue.NO_PATH_OF_THIS_SYSTEM, string.Empty);
        }
    }

    /// <summary>
    /// Says why an entry names no usable folder on this computer.
    /// </summary>
    /// <param name="entry">The resolved entry.</param>
    /// <param name="folderExists">Whether its folder exists, as far as the caller checked.</param>
    /// <returns>The reason, or null when the entry names a folder which exists.</returns>
    public static string? DescribeIssue(FolderListEntry entry, bool folderExists) => entry.Issue switch
    {
        FolderListEntryIssue.NONE when folderExists => null,
        FolderListEntryIssue.NONE => TB("This folder does not exist on this computer right now."),
        FolderListEntryIssue.NO_FULL_PATH => TB("This entry names no folder by its full path."),
        FolderListEntryIssue.NO_HOME_FOLDER => TB("AI Studio cannot use this entry, because the system names no home folder."),
        FolderListEntryIssue.VARIABLE_NOT_SET => string.Format(TB("AI Studio cannot use this entry, because the variable {0} is not set on this computer."), entry.MissingVariable),
        FolderListEntryIssue.NO_PATH_OF_THIS_SYSTEM => TB("AI Studio cannot use this entry, because it is a path of another operating system."),
        _ => throw new ArgumentOutOfRangeException(nameof(entry)),
    };

    /// <summary>
    /// Adds a folder the user chose to a list, unless the list names it already.
    /// </summary>
    /// <remarks>
    /// The home folder itself joins the list as ~, so that the list reads as its default does and travels to
    /// another computer. Every other folder joins by its full path.
    /// </remarks>
    /// <param name="text">The list.</param>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="homeFolder">The home folder of the user, see HomeFolder; null when the system names none.</param>
    /// <param name="newText">The list with the folder, or the list as it was when the folder did not join.</param>
    /// <returns>Whether the folder joined, and why not.</returns>
    public static FolderListAddResult TryAdd(string? text, string folderPath, string? homeFolder, out string newText)
    {
        var entries = Parse(text);
        newText = Join(entries);
        if (folderPath.IndexOfAny(SEPARATORS) >= 0)
            return FolderListAddResult.SEPARATOR_IN_PATH;

        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));
        if (Resolve(entries, homeFolder).Any(entry => entry.FullPath is not null && PathTools.COMPARER.Equals(entry.FullPath, fullPath)))
            return FolderListAddResult.ALREADY_LISTED;

        var isHomeFolder = homeFolder is not null && PathTools.COMPARER.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(homeFolder)), fullPath);
        newText = Join([..entries, isHomeFolder ? HOME_FOLDER : fullPath]);
        return FolderListAddResult.ADDED;
    }

    private static bool IsHomeFolderEntry(string entry) => string.Equals(entry, HOME_FOLDER, StringComparison.Ordinal)
                                                          || (entry.StartsWith(HOME_FOLDER, StringComparison.Ordinal) && entry.Length > HOME_FOLDER.Length && entry[HOME_FOLDER.Length] is '/' or '\\');

    private static bool StartsWithVariable(string entry) => VariablePattern().Match(entry) is { Success: true, Index: 0 };

    /// <summary>
    /// Whether an entry is a full path on Unix, on Windows, or of a share on Windows, wherever AI Studio runs.
    /// </summary>
    private static bool IsFullPathOfAnySystem(string entry) => entry.StartsWith('/')
                                                            || entry.StartsWith(@"\\", StringComparison.Ordinal)
                                                            || (entry.Length >= 3 && char.IsAsciiLetter(entry[0]) && entry[1] == ':' && entry[2] is '\\' or '/');

    /// <summary>
    /// Replaces every %NAME% by the value of its environment variable.
    /// </summary>
    /// <remarks>
    /// Environment.ExpandEnvironmentVariables would keep a variable which is not set as it is, and the entry would
    /// then name a folder called %NAME%. A variable set to an empty value counts as not set, since it would turn
    /// %USERPROFILE%\Documents into \Documents, a folder of somebody else.
    /// </remarks>
    private static bool TryExpandVariables(string text, out string expanded, out string missingVariable)
    {
        var missing = string.Empty;
        expanded = VariablePattern().Replace(text, match =>
        {
            var value = Environment.GetEnvironmentVariable(match.Groups[1].Value);
            if (!string.IsNullOrEmpty(value))
                return value;

            if (missing.Length == 0)
                missing = match.Groups[1].Value;

            return match.Value;
        });

        missingVariable = missing;
        return missing.Length == 0;
    }

    /// <summary>
    /// A variable such as %USERPROFILE% or %ProgramFiles(x86)%, but not the percent signs of 50% and 20%.
    /// </summary>
    [GeneratedRegex("%([A-Za-z_][A-Za-z0-9_()]*)%")]
    private static partial Regex VariablePattern();
}