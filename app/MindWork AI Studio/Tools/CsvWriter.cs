using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Tools;

/// <summary>
/// Writes rows of character-separated values. Fields are quoted according to RFC 4180 using the
/// separator of the respective file, and a field which a spreadsheet would compute as a formula
/// gets a guard, so that the spreadsheet shows it as text. A finished text, such as a table which
/// a model wrote, gets the same guard through GuardFormulas.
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
    /// The separators a spreadsheet may split a file at: the comma or the semicolon, depending on its
    /// language, and the tab.
    /// </summary>
    internal const string SEPARATORS_OF_SPREADSHEETS = ",;\t";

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
    /// Guards every field of a finished CSV or TSV text which a spreadsheet would compute as a
    /// formula, and leaves the rest of the text as it is.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A model writes such a text whenever it is asked for a CSV file, with the separator it chose,
    /// while a spreadsheet splits the file at the separator of its own language. So we read the text
    /// once for each separator a spreadsheet may use, and every field one of these readings finds gets
    /// the guard when it starts like a formula. A guard which one reading puts in front of a field may
    /// stand inside a field of another reading, where it changes nothing but the text.
    /// </para>
    /// <para>
    /// Such a reading may see a row of numbers as one field, e.g., -12.5,45.3 when it splits at
    /// semicolons. A field which holds nothing but numbers and separators stays as it is: without a
    /// letter besides the E of an exponent, a formula can neither call a function nor reach a cell, a
    /// link, or another program. A row which starts with a signed number and goes on with text gets
    /// the guard all the same, so its first field turns into text.
    /// </para>
    /// <para>
    /// Unlike the guard of ToRow, this one never comes off again. A field which already starts with an
    /// apostrophe therefore stays as it is: a spreadsheet shows it as text anyway.
    /// </para>
    /// </remarks>
    /// <param name="csv">The text of the file.</param>
    /// <returns>The text with the guards.</returns>
    public static string GuardFormulas(string csv) => GuardFormulas(csv, separatorsWithinQuotes: string.Empty);

    /// <summary>
    /// Guards the fields of rows which are added to a finished CSV or TSV text, as the overload for a whole text does.
    /// </summary>
    /// <param name="csv">The rows. They begin on a line of their own.</param>
    /// <param name="separatorsWithinQuotes">The separators of spreadsheets for which the text before the rows ends inside
    /// of a quoted field, so that the rows go on with that field, see CsvTextEnd.</param>
    /// <param name="checkedRowStarts">Where a row begins with something which has to stay as it is, such as a number,
    /// although a reading may take the row for a single field which starts like a formula. Whoever names such a position
    /// sees to it that this field is no formula, see TableTextFormat; null when there is none.</param>
    /// <returns>The rows with the guards.</returns>
    internal static string GuardFormulas(string csv, string separatorsWithinQuotes, IReadOnlySet<int>? checkedRowStarts = null)
    {
        var guardPositions = new SortedSet<int>();
        foreach (var separator in SEPARATORS_OF_SPREADSHEETS)
        {
            if (!separatorsWithinQuotes.Contains(separator))
            {
                FindFieldsToGuard(csv, separator, guardPositions);
                continue;
            }

            // The field began in the text before the rows, which stand on a line of their own. So what they begin with
            // is never the start of a field:
            const string TEXT_BEFORE = "\"\n";
            var positionsBehindText = new SortedSet<int>();
            FindFieldsToGuard($"{TEXT_BEFORE}{csv}", separator, positionsBehindText);
            guardPositions.UnionWith(positionsBehindText.Select(position => position - TEXT_BEFORE.Length));
        }

        if (checkedRowStarts is not null)
            guardPositions.ExceptWith(checkedRowStarts);

        if (guardPositions.Count is 0)
            return csv;

        var guarded = new StringBuilder(csv.Length + guardPositions.Count);
        var copied = 0;
        foreach (var position in guardPositions)
        {
            guarded.Append(csv, copied, position - copied).Append(FORMULA_GUARD);
            copied = position;
        }

        return guarded.Append(csv, copied, csv.Length - copied).ToString();
    }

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
        // A number such as -5, +3,2, or -1.5E-10 is no formula. It stays as it is, so that it remains a number
        // in the spreadsheet:
        var start = text.AsSpan().TrimStart(FORMULA_GUARD);
        return StartsLikeFormula(start) && !SignedNumber().IsMatch(start);
    }

    /// <summary>
    /// Tells whether a spreadsheet takes the text for a formula, judged by its first character.
    /// </summary>
    internal static bool StartsLikeFormula(ReadOnlySpan<char> text) => !text.IsEmpty && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r';

    /// <summary>
    /// Reads the text the way a spreadsheet does which splits it at the given separator, and notes
    /// where a field needs the guard.
    /// </summary>
    /// <param name="csv">The text of the file.</param>
    /// <param name="separator">The separator to split at.</param>
    /// <param name="guardPositions">Collects where a guard goes: at the start of a field, or right
    /// after the opening quote of a quoted one.</param>
    private static void FindFieldsToGuard(string csv, char separator, ISet<int> guardPositions)
    {
        var field = new StringBuilder();
        var position = 0;
        while (true)
        {
            field.Clear();
            var guardPosition = position;
            if (position < csv.Length && csv[position] is '"')
            {
                guardPosition = position + 1;
                position = ReadQuotedField(csv, guardPosition, field);
            }

            // Whatever stands between a closing quote and the next separator, a spreadsheet appends
            // to the field:
            while (position < csv.Length && csv[position] != separator && csv[position] is not ('\r' or '\n'))
                field.Append(csv[position++]);

            var text = field.ToString();
            if (StartsLikeFormula(text) && !SignedNumbers().IsMatch(text))
                guardPositions.Add(guardPosition);

            if (position >= csv.Length)
                return;

            // CR LF ends a row just as a single CR or LF does:
            if (csv[position] is '\r' && position + 1 < csv.Length && csv[position + 1] is '\n')
                position++;

            position++;
        }
    }

    /// <summary>
    /// Reads a quoted field up to its closing quote, where two quotes stand for one.
    /// </summary>
    /// <param name="csv">The text of the file.</param>
    /// <param name="position">The position right after the opening quote.</param>
    /// <param name="field">Receives the text of the field.</param>
    /// <returns>The position after the closing quote, or the end of the text when the quote is missing.</returns>
    internal static int ReadQuotedField(string csv, int position, StringBuilder field)
    {
        while (position < csv.Length)
        {
            if (csv[position] is not '"')
                field.Append(csv[position++]);
            else if (position + 1 < csv.Length && csv[position + 1] is '"')
            {
                field.Append('"');
                position += 2;
            }
            else
                return position + 1;
        }

        return position;
    }

    /// <summary>
    /// A number with a sign, also one with an exponent, such as -1.5E-10.
    /// </summary>
    [GeneratedRegex(@"^[+-][0-9]+(?:[.,][0-9]+)?(?:[eE][+-]?[0-9]+)?\z")]
    private static partial Regex SignedNumber();

    /// <summary>
    /// Numbers, the first of them with a sign, between decimal marks and the separators of spreadsheets.
    /// </summary>
    [GeneratedRegex(@"^[+-][0-9]+(?:[eE][+-]?[0-9]+)?(?:[.,;\t] *[+-]?[0-9]+(?:[eE][+-]?[0-9]+)?)*\z")]
    private static partial Regex SignedNumbers();
}