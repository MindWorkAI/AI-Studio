using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// The formulas in the rows of a sheet which a part of a workbook holds, as the runtime sends them.
/// </summary>
public sealed class FileSheetFormulas
{
    /// <summary>
    /// The name of the sheet, as the facts about the file give it.
    /// </summary>
    [JsonPropertyName("sheet_name")]
    public string SheetName { get; set; } = string.Empty;

    /// <summary>
    /// The letters of the column in which each row of the content starts: the content names no columns.
    /// </summary>
    [JsonPropertyName("first_column")]
    public string FirstColumn { get; set; } = string.Empty;

    [JsonPropertyName("formulas")]
    public List<FileFormula> Formulas { get; set; } = [];

    /// <summary>
    /// Whether these rows hold formulas which the runtime cannot show, as those of an XLS, XLSB, or ODS file.
    /// </summary>
    [JsonPropertyName("has_hidden")]
    public bool HasHidden { get; set; }

    /// <summary>
    /// A row whose formulas did not all fit into the part although the row itself did, or null.
    /// </summary>
    [JsonPropertyName("incomplete_row")]
    public int? IncompleteRow { get; set; }

    /// <summary>
    /// The formulas in front of a row.
    /// </summary>
    /// <param name="row">The first row which is left out.</param>
    public FileSheetFormulas InFrontOf(int row) => new()
    {
        SheetName = this.SheetName,
        FirstColumn = this.FirstColumn,
        Formulas = [..this.Formulas.Where(formula => formula.FirstRow < row).Select(formula => formula.UpTo(row - 1))],
        HasHidden = this.HasHidden,
        IncompleteRow = this.IncompleteRow < row ? this.IncompleteRow : null
    };

    /// <summary>
    /// The formulas from a row on. A formula which was copied from above that row stays as it is, since it reads as the one
    /// of its first cell.
    /// </summary>
    /// <param name="row">The first row which is kept.</param>
    public FileSheetFormulas From(int row) => new()
    {
        SheetName = this.SheetName,
        FirstColumn = this.FirstColumn,
        Formulas = [..this.Formulas.Where(formula => formula.LastRow >= row)],
        HasHidden = this.HasHidden,
        IncompleteRow = this.IncompleteRow >= row ? this.IncompleteRow : null
    };
}