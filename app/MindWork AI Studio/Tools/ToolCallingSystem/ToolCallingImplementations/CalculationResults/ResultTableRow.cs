using System.Text.Json.Nodes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// One row of a stored table.
/// </summary>
/// <param name="cells">The cells to return, each in the form TableCells gives a cell of its type; null for a missing value.</param>
/// <param name="searchedCells">The cells to search. A single one is also the one to compare.</param>
/// <param name="row">The number of the row, from 1.</param>
internal sealed class ResultTableRow(IReadOnlyList<string?> cells, IReadOnlyList<string?> searchedCells, int row) : ResultEntry(row, row)
{
    /// <summary>
    /// What a cell takes in the JSON besides its text: the quotation marks and the comma, or null for a missing value.
    /// </summary>
    private const int CHARACTERS_AROUND_CELL = 4;

    /// <inheritdoc />
    public override IReadOnlyList<string?> Texts => cells;

    /// <inheritdoc />
    public override IReadOnlyList<string?> SearchedTexts => searchedCells;

    /// <inheritdoc />
    public override int CharactersAroundTexts => 30 + cells.Count * CHARACTERS_AROUND_CELL;

    /// <inheritdoc />
    protected override string? NumberText => searchedCells.Count == 1 ? searchedCells[0] : null;

    /// <inheritdoc />
    public override JsonObject ToJson(IReadOnlyList<string> filteredTexts) => new()
    {
        ["row"] = this.Row,
        ["cells"] = new JsonArray([..cells.Select((cell, index) => cell is null ? null : JsonValue.Create(filteredTexts[index]))]),
    };
}