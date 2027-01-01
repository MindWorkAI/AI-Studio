using System.Text.Json.Serialization;

using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// How the file of a stored table keeps one of its columns.
/// </summary>
public sealed record CalculationResultColumn
{
    /// <summary>
    /// The types a column of a stored table may have. Formulas are none of them, since a tool stores what they result in.
    /// </summary>
    private static readonly Dictionary<string, TableColumnType> TYPES = Enum.GetValues<TableColumnType>()
        .Where(type => type is not TableColumnType.FORMULA)
        .ToDictionary(type => type.ToString(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The name of the column.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// What the cells of the column hold, by the name the file keeps, e.g., number.
    /// </summary>
    /// <remarks>
    /// Read as a text, since a newer version of AI Studio may know more types. The cells are texts whatever their type, so
    /// one nobody knows is no reason to refuse the file.
    /// </remarks>
    [JsonPropertyName("type")]
    public string? TypeName { get; set; }

    /// <summary>
    /// How a spreadsheet and the user see the numbers of the column, e.g., #,##0.00 €, see TableNumberFormat.Text; null when nothing says so.
    /// </summary>
    /// <remarks>
    /// The cells keep all of their digits. Only what TableNumberFormat.TryRead knows is taken from a file, since it may come
    /// from a chat which somebody imported, and a format which Excel cannot read damages a whole file.
    /// </remarks>
    public string? Format { get; set; }

    /// <summary>
    /// Turns a column of a table into the one its file keeps.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <exception cref="InvalidOperationException">The column holds formulas, which is a mistake of the caller.</exception>
    internal static CalculationResultColumn Of(TableColumn column) => TYPES.ContainsKey(column.Type.ToString())
        ? new() { Name = column.Name, TypeName = NameOf(column.Type), Format = column.Format?.Text }
        : throw new InvalidOperationException($"A stored table cannot have a column of the type {column.Type}.");

    /// <summary>
    /// The name by which the file keeps a type, e.g., number.
    /// </summary>
    /// <param name="type">The type.</param>
    internal static string NameOf(TableColumnType type) => type.ToString().ToLowerInvariant();

    /// <summary>
    /// The column as every other table has it. One whose type this version of AI Studio does not know holds texts, and a
    /// format which it does not know is left out.
    /// </summary>
    internal TableColumn ToTableColumn()
    {
        var type = TYPES.GetValueOrDefault(this.TypeName ?? string.Empty, TableColumnType.TEXT);
        var format = type is TableColumnType.NUMBER && TableNumberFormat.TryRead(this.Format ?? string.Empty, out var knownFormat) ? knownFormat : null;
        return new(this.Name ?? string.Empty, type, format);
    }
}