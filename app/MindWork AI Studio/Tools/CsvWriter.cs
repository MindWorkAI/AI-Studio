using System.Globalization;
using System.Text.RegularExpressions;

namespace AIStudio.Tools;

/// <summary>
/// Writes rows of character-separated values. Fields are quoted according to RFC 4180 using the
/// separator of the respective file, and a field which a spreadsheet would compute as a formula
/// gets a guard, so that the spreadsheet shows it as text.
/// </summary>
public static partial class CsvWriter
{
    /// <summary>
    /// The end of every row: CR LF, as RFC 4180 asks for, on every system.
    /// </summary>
    public const string ROW_END = "\r\n";

    /// <summary>
    /// The character in front of a field which tells a spreadsheet to show the field as text.
    /// </summary>
    private const char FORMULA_GUARD = '\'';

    /// <summary>
    /// The separator a spreadsheet expects from a CSV file written for the given language.
    /// </summary>
    /// <remarks>
    /// Wherever a comma separates the decimals of a number, it cannot separate the columns of a
    /// file as well: German Excel therefore expects a semicolon and puts a comma-separated file
    /// into a single column. This is the same rule Excel itself follows when it writes a CSV, so
    /// we ask the culture rather than keeping a list of languages of our own.
    /// </remarks>
    /// <param name="ietfTag">The IETF tag of the language, for example "de-DE".</param>
    /// <returns>The separator to write with.</returns>
    public static char SeparatorFor(string ietfTag)
    {
        if (string.IsNullOrWhiteSpace(ietfTag))
            return ',';

        try
        {
            var culture = CultureInfo.GetCultureInfo(ietfTag);
            return culture.NumberFormat.NumberDecimalSeparator is "," ? ';' : ',';
        }
        catch (CultureNotFoundException)
        {
            return ',';
        }
    }

    /// <summary>
    /// Joins the given fields into one row.
    /// </summary>
    /// <param name="separator">The separator between two fields.</param>
    /// <param name="fields">The fields of the row.</param>
    /// <returns>The row, without a line ending.</returns>
    public static string ToRow(char separator, params string[] fields) => string.Join(separator, fields.Select(field => ToField(field, separator)));

    /// <summary>
    /// Gives back the text of a field which ToRow wrote, without the guard against formulas.
    /// </summary>
    /// <remarks>
    /// Whoever reads a file of ours back, such as the batch processing assistant when it continues
    /// a run, gets exactly the text that went in. Files written before the guard existed have none,
    /// and their fields come back unchanged, unless one starts with an apostrophe in front of a
    /// formula: it loses that apostrophe.
    /// </remarks>
    /// <param name="field">The field as a CSV parser read it, i.e., without the quotes of RFC 4180.</param>
    /// <returns>The text of the field.</returns>
    public static string RemoveFormulaGuard(string field) => field.Length > 1 && field[0] is FORMULA_GUARD && NeedsFormulaGuard(field) ? field[1..] : field;

    /// <summary>
    /// Guards and quotes one field.
    /// </summary>
    private static string ToField(string text, char separator)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // Excel and LibreOffice Calc compute a field which starts like a formula, and a formula can
        // fetch content from the web or open links. Our fields come mostly from AI answers, which a
        // processed document may steer by a prompt injection, and from file names. The guard lets
        // the spreadsheet show such a field as the text it is:
        if (NeedsFormulaGuard(text))
            text = FORMULA_GUARD + text;

        // Quoting the complete field is important for long and multi-line AI
        // answers: neither separators nor line breaks within an answer may
        // create another column or row.
        if (!text.Contains(separator) && !text.Contains('"') && !text.Contains('\n') && !text.Contains('\r'))
            return text;

        return $"""
                "{text.Replace("\"", "\"\"")}"
                """;
    }

    /// <summary>
    /// Tells whether a spreadsheet would compute the text as a formula, after any guards in front of it.
    /// </summary>
    /// <remarks>
    /// Looking past the guards keeps the guard reversible: a text which itself starts with an
    /// apostrophe in front of a formula gets one more, so that RemoveFormulaGuard takes away only
    /// the one we added.
    /// </remarks>
    private static bool NeedsFormulaGuard(string text)
    {
        var start = text.AsSpan().TrimStart(FORMULA_GUARD);
        if (start.IsEmpty || start[0] is not ('=' or '+' or '-' or '@' or '\t' or '\r'))
            return false;

        // A number such as -5 or +3,2 is no formula. It stays as it is, so that it remains a number
        // in the spreadsheet:
        return !SignedNumber().IsMatch(start);
    }

    [GeneratedRegex(@"^[+-][0-9]+(?:[.,][0-9]+)?\z")]
    private static partial Regex SignedNumber();
}