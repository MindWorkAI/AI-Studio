using System.Text;
using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// The formulas behind the rows of a part of a workbook, as the runtime sends them for FilePartRequest.WithFormulas. The
/// rows themselves hold the results.
/// </summary>
/// <remarks>
/// The formulas and the names passed the prompt injection filter of the runtime, whose findings come with those of the part.
/// </remarks>
public sealed class FileFormulas
{
    /// <summary>
    /// The sheets with formulas, in the order in which their rows arrived.
    /// </summary>
    [JsonPropertyName("sheets")]
    public List<FileSheetFormulas> Sheets { get; set; } = [];

    /// <summary>
    /// The names which the formulas use, and those which stand behind these names in turn.
    /// </summary>
    [JsonPropertyName("names")]
    public List<FileDefinedName> Names { get; set; } = [];

    /// <summary>
    /// The formulas in front of a row, for a part which is cut there.
    /// </summary>
    /// <param name="sheetNames">The names of all sheets, in the order of the workbook, as the facts about the file give them.</param>
    /// <param name="sheet">The sheet of the first row which is left out.</param>
    /// <param name="row">That row.</param>
    public FileFormulas InFrontOf(IReadOnlyList<string> sheetNames, string? sheet, int row)
    {
        var order = sheetNames.ToList();
        var cutSheet = sheet is null ? -1 : order.IndexOf(sheet);
        return this.With([
            ..this.Sheets
                .Where(formulas => formulas.SheetName == sheet || order.IndexOf(formulas.SheetName) < cutSheet)
                .Select(formulas => formulas.SheetName == sheet ? formulas.InFrontOf(row) : formulas)
        ]);
    }

    /// <summary>
    /// The formulas of a part of a single sheet without those of the first line, which came along in front of the part.
    /// </summary>
    /// <param name="row">The first row of the part.</param>
    public FileFormulas From(int row) => this.With([..this.Sheets.Select(formulas => formulas.From(row))]);

    /// <summary>
    /// The formulas of a single sheet, with the names they use.
    /// </summary>
    /// <param name="sheet">The name of the sheet.</param>
    public FileFormulas OfSheet(string? sheet) => this.With([..this.Sheets.Where(formulas => formulas.SheetName == sheet)]);

    /// <summary>
    /// These formulas, with the note that those of a row are missing although the part holds the row.
    /// </summary>
    /// <param name="sheet">The sheet of the row.</param>
    /// <param name="row">The row.</param>
    public FileFormulas WithIncompleteRow(string? sheet, int row)
    {
        var noted = this.Sheets.FirstOrDefault(formulas => formulas.SheetName == sheet) ?? new() { SheetName = sheet ?? string.Empty };
        var withNote = new FileSheetFormulas { SheetName = noted.SheetName, FirstColumn = noted.FirstColumn, Formulas = noted.Formulas, HasHidden = noted.HasHidden, IncompleteRow = row };
        return new() { Sheets = [..this.Sheets.Where(formulas => formulas != noted), withNote], Names = this.Names };
    }

    /// <summary>
    /// The formulas of some sheets, with the names they still use.
    /// </summary>
    /// <remarks>
    /// Whether a formula uses a name is told by its text alone, so a short name may stay although it is only a part of
    /// another word. That costs a few tokens, while a missing name would leave a formula unclear.
    /// </remarks>
    private FileFormulas With(List<FileSheetFormulas> sheets)
    {
        var text = new StringBuilder();
        foreach (var formula in sheets.SelectMany(formulas => formulas.Formulas))
            text.Append(formula.Formula).Append('\n');

        var used = new HashSet<FileDefinedName>();
        var foundMore = this.Names.Count > 0;
        while (foundMore)
        {
            foundMore = false;
            var usingText = text.ToString().Normalize(NormalizationForm.FormC);
            foreach (var name in this.Names.Where(name => !used.Contains(name) && usingText.Contains(name.Name.Normalize(NormalizationForm.FormC), StringComparison.OrdinalIgnoreCase)))
            {
                used.Add(name);
                text.Append(name.Target).Append('\n');
                foundMore = true;
            }
        }

        return new() { Sheets = sheets, Names = [..this.Names.Where(used.Contains)] };
    }
}