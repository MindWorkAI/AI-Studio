using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Computes the formulas of a table which a model passed, and tells the model what they came to.
/// </summary>
/// <remarks>
/// A model never computes a value itself, and learns the results from here: what it says about the file is then what
/// stands in it.
/// </remarks>
internal static class TableComputation
{
    /// <summary>
    /// How many results the model learns from the beginning of a table, and as many again from its end, where the totals are.
    /// </summary>
    private const int MAX_RESULTS_AT_EACH_END = 20;

    private const int MAX_RESULT_CHARACTERS = 200;

    /// <summary>
    /// Computes the formulas, if there are any.
    /// </summary>
    /// <remarks>
    /// The names of the input values get their check here as well, so a table with nothing but them takes the same way.
    /// </remarks>
    /// <param name="table">The table. When it holds formulas or input values, Workbooks.Check found nothing wrong with it.</param>
    /// <param name="target">The file, for the refusal.</param>
    /// <param name="ietfTag">The IETF tag of the language whose spreadsheets shall read the file; a formula may turn a number into a text.</param>
    /// <param name="rustService">The runtime, which computes.</param>
    /// <param name="logger">Where it says why the runtime failed.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ArgumentException">A formula cannot be computed, or its result cannot stand in the file.</exception>
    /// <exception cref="ToolExecutionBlockedException">The runtime failed.</exception>
    public static async Task<ComputedTable> ComputeAsync(TableData table, FileWriteTarget target, string ietfTag, RustService rustService, ILogger logger, CancellationToken token)
    {
        var formulaCount = table.CountFormulas();
        if (formulaCount == 0 && table.Inputs.Count == 0)
            return ComputedTable.WithoutFormulas(table);

        var usesDecimalComma = TableTextFormat.ForNewFile(isTabSeparated: false, ietfTag).DecimalMark is ',';
        var answer = await rustService.ComputeFormulasAsync(TableFormulas.CreateRequest(table, usesDecimalComma), token);
        if (!answer.Success)
            throw FileWritingRefusals.TableNotCreated(target);

        var report = new FormulaIssueReport(table);
        foreach (var issue in answer.Issues)
            report.Add(issue);

        report.ThrowIfAny();
        if (answer.Results.Count != formulaCount || answer.InputNames.Count != table.Inputs.Count)
        {
            logger.LogError("The runtime returned {ResultCount} results for {FormulaCount} formulas, and {NameCount} names for {InputCount} input values.", answer.Results.Count, formulaCount, answer.InputNames.Count, table.Inputs.Count);
            throw FileWritingRefusals.TableNotCreated(target);
        }

        var computed = new ComputedTable(table, answer.Results, answer.InputNames);
        CheckResults(computed, report);
        return computed;
    }

    /// <summary>
    /// Checks what only the app knows about the results: the types of the columns, and what a file can hold.
    /// </summary>
    private static void CheckResults(ComputedTable computed, FormulaIssueReport report)
    {
        foreach (var result in computed.Results)
        {
            var cell = computed.CellAt(result.Cell.Row - 2, result.Cell.Column - 1);
            if (cell.Type is TableColumnType.NUMBER && computed.Table.Columns[result.Cell.Column - 1].Type is TableColumnType.DATE)
                report.Add(result.Cell, $"The result is {cell.Text}, but the column is of the type date, and a spreadsheet counts its days with whole numbers from {WorkbookCells.DayNumberOf("1900-03-01")}, which is 1900-03-01, to {WorkbookCells.DayNumberOf("9999-12-31")}, which is 9999-12-31.");

            if (!TableCells.HoldsOnlyText(cell.Text))
                report.Add(result.Cell, "The result holds a control character other than a tab or a line break, which cannot stand in a cell.");
        }

        report.ThrowIfAny();
    }

    /// <summary>
    /// Adds to the result of a call what the formulas came to, and what may be a slip of the model.
    /// </summary>
    /// <remarks>
    /// All of it follows from what the model wrote itself, so nothing here is a text from outside, which would have to pass
    /// the filter for prompt injections.
    /// </remarks>
    /// <param name="result">The result of the call.</param>
    /// <param name="computed">The table.</param>
    public static void AddTo(JsonObject result, ComputedTable computed)
    {
        var textsLikeFormulas = computed.Table.CountTextsLikeFormulas();
        if (textsLikeFormulas > 0)
            result["text_cells_beginning_with_equals_sign"] = textsLikeFormulas;

        var unusedInputs = computed.FindUnusedInputs();
        if (unusedInputs.Count > 0)
            result["inputs_no_formula_uses"] = new JsonArray([..unusedInputs.Select(name => JsonValue.Create(name))]);

        var formulas = computed.Results.ToList();
        if (formulas.Count == 0)
            return;

        var values = new JsonObject();
        foreach (var formula in formulas.Take(MAX_RESULTS_AT_EACH_END).Concat(formulas.Skip(Math.Max(MAX_RESULTS_AT_EACH_END, formulas.Count - MAX_RESULTS_AT_EACH_END))))
            values[formula.Cell.Name] = ToJson(computed.CellAt(formula.Cell.Row - 2, formula.Cell.Column - 1));

        result["formulas"] = formulas.Count;
        result["formula_results"] = values;
        if (values.Count < formulas.Count)
            result["formula_results_left_out"] = formulas.Count - values.Count;
    }

    private static JsonValue ToJson(TableCell cell) => cell.Type switch
    {
        // With the decimals which the user sees, so that the answer says the same as the file:
        TableColumnType.NUMBER => JsonValue.Create(double.Parse(cell.RoundedText, NumberStyles.Float, CultureInfo.InvariantCulture)),
        TableColumnType.BOOLEAN => JsonValue.Create(cell.Text is TableCells.TRUE_TEXT),
        _ => JsonValue.Create(cell.Text.Shorten(MAX_RESULT_CHARACTERS)),
    };
}