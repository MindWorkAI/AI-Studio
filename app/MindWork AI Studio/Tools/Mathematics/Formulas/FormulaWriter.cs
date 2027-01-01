using System.Text.Json.Nodes;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// Writes the formulas of the formula book into the results of the tools, so that a model reads them the same way everywhere.
/// </summary>
/// <remarks>
/// Use it inside a computation of MathComputationService, which writes the LaTeX.
/// </remarks>
public static class FormulaWriter
{
    /// <summary>
    /// What a formula without a source says instead, so that no model makes one up.
    /// </summary>
    public const string NO_SOURCE = "No source is listed: this formula is common knowledge.";

    /// <summary>
    /// What a formula says when the chat offers none of the tools which compute with it, so that no model calls one which is missing.
    /// </summary>
    public const string NO_TOOL = "This chat has no tool which computes with this formula.";

    /// <summary>
    /// The last value of the index in the example of a sum which is written out. It shows three terms for a sum from 0.
    /// </summary>
    private const int LAST_POSITION_OF_EXAMPLE = 2;

    /// <summary>
    /// Names a formula, for the result of a tool which computed with it.
    /// </summary>
    /// <param name="formula">The formula.</param>
    /// <returns>The ID, by which a model looks everything else up, and the LaTeX to show.</returns>
    public static JsonObject WriteReference(Formula formula) => new()
    {
        ["id"] = formula.Id,
        ["latex"] = FormulaExpression.Read(formula).ToLatex(),
    };

    /// <summary>
    /// Writes everything the book knows about a formula.
    /// </summary>
    /// <param name="formula">The formula.</param>
    /// <param name="offeredToolIds">The IDs of the tools which the model may call.</param>
    /// <returns>The whole entry.</returns>
    public static JsonObject WriteEntry(Formula formula, IReadOnlySet<string> offeredToolIds)
    {
        var expression = FormulaExpression.Read(formula);
        var entry = WriteReference(formula);
        entry["name"] = formula.Name;
        entry["description"] = formula.Description;
        entry["variables"] = new JsonObject(formula.AllVariables.Select(variable => KeyValuePair.Create<string, JsonNode?>(variable.Symbol, variable.Meaning)));
        if (formula.Conditions.Count > 0)
            entry["conditions"] = WriteList(formula.Conditions.Select(condition => condition.Relation is null ? condition.Explanation : $"{condition.Relation}: {condition.Explanation}"));

        entry["expression"] = expression.ToText();
        if (formula.AllVariables.Any(variable => variable.Index is not null))
            entry["written_out_example"] = expression.WriteOut(LAST_POSITION_OF_EXAMPLE).ToText();

        if (formula.ComputedBy.FirstOrDefault(offeredToolIds.Contains) is { } toolId)
            entry["compute_with"] = toolId;
        else
            entry["compute_note"] = NO_TOOL;

        if (formula.Related.Count > 0)
            entry["related"] = WriteList(formula.Related);

        if (formula.Sources.Count is 0)
            entry["source_note"] = NO_SOURCE;
        else
            entry["sources"] = new JsonArray([..formula.Sources.Select(source => new JsonObject
            {
                ["title"] = source.Title,
                ["address"] = source.Address,
                ["language"] = source.Language,
            })]);

        return entry;
    }

    private static JsonArray WriteList(IEnumerable<string> texts) => new([..texts.Select(text => JsonValue.Create(text))]);
}