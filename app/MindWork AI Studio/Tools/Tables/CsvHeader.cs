using System.Text;

namespace AIStudio.Tools.Tables;

/// <summary>
/// The first row of a CSV or TSV file, as a spreadsheet reads it which splits the file at a certain separator.
/// </summary>
/// <param name="Separator">The separator.</param>
/// <param name="Names">The names of the columns, without quotes; at least one, which may be empty.</param>
/// <param name="RowEnd">The line break behind the row; null when the text ends before one.</param>
internal sealed record CsvHeader(char Separator, IReadOnlyList<string> Names, string? RowEnd)
{
    /// <summary>
    /// Reads the first row.
    /// </summary>
    /// <param name="text">The beginning of the file, without a byte order mark.</param>
    /// <param name="separator">The separator to split at.</param>
    public static CsvHeader Read(string text, char separator)
    {
        var names = new List<string>();
        var name = new StringBuilder();
        var position = 0;
        while (true)
        {
            name.Clear();
            if (position < text.Length && text[position] is '"')
                position = CsvWriter.ReadQuotedField(text, position + 1, name);

            // Whatever stands between a closing quote and the next separator belongs to the field as well:
            while (position < text.Length && text[position] != separator && text[position] is not ('\r' or '\n'))
                name.Append(text[position++]);

            names.Add(name.ToString());
            if (position >= text.Length)
                return new(separator, names, null);

            if (text[position] != separator)
                return new(separator, names, text.AsSpan(position).StartsWith("\r\n") ? "\r\n" : text[position].ToString());

            position++;
        }
    }

    /// <summary>
    /// Whether the row names the same columns in the same order.
    /// </summary>
    /// <remarks>
    /// Neither spaces around a name nor apostrophes count, since the guard against formulas is one, nor how an umlaut is
    /// composed: a file from a Mac may hold the same name in other characters.
    /// </remarks>
    /// <param name="columns">The columns.</param>
    public bool Matches(IReadOnlyList<TableColumn> columns) => this.Names.Select(Simplify).SequenceEqual(columns.Select(column => Simplify(column.Name)), StringComparer.Ordinal);

    private static string Simplify(string name) => name.Replace("'", string.Empty).Trim().Normalize(NormalizationForm.FormC);
}