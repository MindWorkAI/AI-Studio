using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Writes the formulas behind the rows of a workbook as the model reads them in a result of Read File.
/// </summary>
/// <remarks>
/// The content of the part holds the results of the formulas, and names neither columns nor cells. So each sheet tells in
/// which column its rows start, and each formula the cells which hold it, a formula copied downwards once for all of them.
/// The model passes these formulas to Create Table when it writes the table anew, see CreateTableTool.
/// </remarks>
internal static class FileFormulasDescription
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileFormulasDescription).Namespace, nameof(FileFormulasDescription));

    /// <summary>
    /// The field of the result which holds the formulas.
    /// </summary>
    internal const string FIELD = "formulas";

    /// <summary>
    /// Describes the formulas of a part.
    /// </summary>
    /// <param name="formulas">The formulas behind the rows of the part.</param>
    /// <returns>The description, or null when there is no formula to show.</returns>
    public static JsonObject? Describe(FileFormulas? formulas)
    {
        if (formulas?.Sheets.Any(sheet => sheet.Formulas.Count > 0) is not true)
            return null;

        var sheets = new JsonArray();
        foreach (var sheet in formulas.Sheets.Where(sheet => sheet.Formulas.Count > 0))
            sheets.Add(new JsonObject
            {
                [ReadFileTool.SHEET_ARGUMENT] = sheet.SheetName,
                ["first_column"] = sheet.FirstColumn,
                [FIELD] = new JsonArray([..sheet.Formulas.Select(formula => new JsonObject { ["cells"] = CellsOf(formula), ["formula"] = formula.Formula })])
            });

        var description = new JsonObject { ["sheets"] = sheets };
        if (formulas.Names.Count > 0)
            description["names"] = new JsonArray([..formulas.Names.Select(name => new JsonObject { ["name"] = name.Name, ["refers_to"] = name.Target })]);

        return description;
    }

    /// <summary>
    /// The formulas as the text the model reads, to measure how much room they take.
    /// </summary>
    /// <param name="formulas">The formulas behind the rows of the part.</param>
    /// <returns>The text, empty when there is no formula to show.</returns>
    public static string Write(FileFormulas? formulas) => Describe(formulas)?.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS) ?? string.Empty;

    /// <summary>
    /// Writes the formulas of a sheet as the user reads them below the answer of the AI, behind the rows which the AI received.
    /// </summary>
    /// <remarks>
    /// The formulas stand in a code block, since nothing in them should turn into a heading, a link, or an image to load.
    /// </remarks>
    /// <param name="formulas">The formulas behind the rows of the part.</param>
    /// <param name="sheet">The name of the sheet.</param>
    /// <returns>The formulas as Markdown, empty when there is no formula to show.</returns>
    public static string WriteForUser(FileFormulas? formulas, string? sheet)
    {
        var ofSheet = formulas?.OfSheet(sheet);
        List<string> lines = [..ofSheet?.Sheets.SelectMany(sheetFormulas => sheetFormulas.Formulas).Select(formula => $"{CellsOf(formula)}: {formula.Formula}") ?? []];
        if (lines.Count == 0)
            return string.Empty;

        lines.AddRange(ofSheet!.Names.Select(name => $"{name.Name}: {name.Target}"));
        var text = string.Join('\n', lines);
        var fence = MarkdownFence.Around([text]);
        return $"\n\n**{TB("Formulas behind these rows")}**\n\n{fence}\n{text}\n{fence}";
    }

    /// <summary>
    /// What the model has to know about formulas which are missing.
    /// </summary>
    /// <param name="formulas">The formulas behind the rows of the part.</param>
    public static IEnumerable<string> DescribeIssues(FileFormulas? formulas)
    {
        if (formulas is null)
            yield break;

        var hidden = formulas.Sheets.Where(sheet => sheet.HasHidden).Select(sheet => $"'{sheet.SheetName}'").ToList();
        if (hidden.Count > 0)
            yield return $"These rows hold formulas which this tool cannot show, in {(hidden.Count is 1 ? "the sheet" : "the sheets")} {string.Join(", ", hidden)}. The content holds only their results.";

        foreach (var sheet in formulas.Sheets)
            if (sheet.IncompleteRow is { } row)
                yield return $"The formulas of row {row.ToString(CultureInfo.InvariantCulture)} in the sheet '{sheet.SheetName}' did not all fit into this part, and the others are missing.";
    }

    private static string CellsOf(FileFormula formula)
    {
        var first = $"{formula.Column}{formula.FirstRow.ToString(CultureInfo.InvariantCulture)}";
        return formula.LastRow > formula.FirstRow ? $"{first}:{formula.Column}{formula.LastRow.ToString(CultureInfo.InvariantCulture)}" : first;
    }
}