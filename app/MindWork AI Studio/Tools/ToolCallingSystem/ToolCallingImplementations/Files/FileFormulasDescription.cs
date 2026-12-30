using AIStudio.Tools.FileReading;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Writes the formulas behind the rows of a workbook as the user reads them below an answer. How the model reads them, see
/// FilePartFormulas.
/// </summary>
internal static class FileFormulasDescription
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileFormulasDescription).Namespace, nameof(FileFormulasDescription));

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
        List<string> lines = [..ofSheet?.Sheets.SelectMany(sheetFormulas => sheetFormulas.Formulas).Select(formula => $"{FilePartFormulas.CellsOf(formula)}: {formula.Formula}") ?? []];
        if (lines.Count == 0)
            return string.Empty;

        lines.AddRange(ofSheet!.Names.Select(name => $"{name.Name}: {name.Target}"));
        var text = string.Join('\n', lines);
        var fence = MarkdownFence.Around([text]);
        return $"\n\n**{TB("Formulas behind these rows")}**\n\n{fence}\n{text}\n{fence}";
    }
}