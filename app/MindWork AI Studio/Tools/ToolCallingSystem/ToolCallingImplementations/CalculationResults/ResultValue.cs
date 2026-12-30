using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// One value of a stored vector or matrix.
/// </summary>
/// <param name="kind">What the result is.</param>
/// <param name="values">The row the value stands in.</param>
/// <param name="position">Which value of the result it is, from 1, row by row.</param>
/// <param name="row">The number of its row, from 1.</param>
/// <param name="column">The number of its column, from 1.</param>
internal sealed class ResultValue(CalculationResultKind kind, CalculationResultRow values, int position, int row, int column) : ResultEntry(position, row)
{
    /// <summary>
    /// The number of its column, from 1.
    /// </summary>
    public int Column => column;

    /// <summary>
    /// The decimal; null for a missing value, and for a result with variables.
    /// </summary>
    public string? Decimal => values.Decimals?[column - 1];

    /// <inheritdoc />
    public override IReadOnlyList<string?> Texts => [this.Exact, this.Decimal];

    /// <inheritdoc />
    public override int CharactersAroundTexts => 50;

    /// <inheritdoc />
    protected override string? NumberText => this.Decimal;

    /// <summary>
    /// The exact form; null for a missing value, and for a result which was only computed numerically.
    /// </summary>
    private string? Exact => values.Exact?[column - 1];

    /// <inheritdoc />
    public override JsonObject ToJson(IReadOnlyList<string> filteredTexts)
    {
        var json = kind is CalculationResultKind.MATRIX ? new JsonObject { ["row"] = this.Row, ["column"] = column } : new JsonObject { ["entry"] = this.Position };

        // Null stands for a missing value, while a result without one of both forms lacks the property:
        if (values.Exact is not null)
            json["exact"] = this.Exact is null ? null : filteredTexts[0];

        if (values.Decimals is not null)
            json["decimal"] = this.Decimal is null ? null : filteredTexts[1];

        return json;
    }
}