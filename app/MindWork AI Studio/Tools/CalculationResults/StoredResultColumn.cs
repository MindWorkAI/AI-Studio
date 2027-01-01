using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// A column of a stored result, as the user sees it.
/// </summary>
/// <param name="Number">Its number in the result, from 1.</param>
/// <param name="Name">What stands above its values.</param>
/// <param name="Type">What its cells hold; the values of a vector or a matrix are numbers.</param>
/// <param name="Format">How its numbers are shown; null for all of their digits.</param>
internal sealed record StoredResultColumn(int Number, string Name, TableColumnType Type, TableNumberFormat? Format = null)
{
    /// <summary>
    /// The CSS class of its cells: numbers stand at the right, so that their digits stand below each other.
    /// </summary>
    public string? CssClass => this.Type is TableColumnType.NUMBER ? "stored-result-number" : null;
}