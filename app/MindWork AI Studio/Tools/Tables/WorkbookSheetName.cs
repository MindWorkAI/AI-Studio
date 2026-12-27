using System.Text;

using AIStudio.Chat;

namespace AIStudio.Tools.Tables;

/// <summary>
/// The names Excel allows for a sheet. It calls a file damaged which holds another one.
/// </summary>
internal static class WorkbookSheetName
{
    /// <summary>
    /// How many characters such a name has at most.
    /// </summary>
    public const int MAX_CHARACTERS = 31;

    /// <summary>
    /// The characters no such name holds, since they have a meaning in the formulas of Excel.
    /// </summary>
    public const string FORBIDDEN_CHARACTERS = @"[]:*?/\";

    /// <summary>
    /// The name Excel keeps for itself, however it is written.
    /// </summary>
    public const string RESERVED_NAME = "History";

    private const string DEFAULT_NAME = "Sheet1";

    /// <summary>
    /// How many dots mark a name which was cut, see StringExtension.Shorten.
    /// </summary>
    private const int DOTS_OF_A_CUT = 3;

    /// <summary>
    /// Whether Excel allows a name.
    /// </summary>
    /// <param name="name">The name.</param>
    public static bool IsValid(string name) => name.Length is > 0 and <= MAX_CHARACTERS
        && !string.IsNullOrWhiteSpace(name)
        && !name.Any(IsForbidden)
        && TableCells.HoldsOnlyText(name)
        && !name.StartsWith('\'')
        && !name.EndsWith('\'')
        && !name.Equals(RESERVED_NAME, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The name of the sheet in a file for which nobody chose one: that of the file, as far as Excel allows it.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    public static string OfFile(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path).Normalize(NormalizationForm.FormC);
        var words = string.Concat(fileName.Select(character => IsForbidden(character) ? ' ' : character)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var name = string.Join(' ', words).Trim('\'', ' ');
        if (name.Length > MAX_CHARACTERS)
            name = name.Shorten(MAX_CHARACTERS - DOTS_OF_A_CUT);

        return IsValid(name) ? name : DEFAULT_NAME;
    }

    private static bool IsForbidden(char character) => char.IsControl(character) || FORBIDDEN_CHARACTERS.Contains(character);
}