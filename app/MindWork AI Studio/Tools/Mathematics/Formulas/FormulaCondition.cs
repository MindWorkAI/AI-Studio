namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// A condition under which a formula holds.
/// </summary>
/// <param name="Explanation">The condition in words, for the model. It ends without a period.</param>
public sealed record FormulaCondition(string Explanation)
{
    /// <summary>
    /// The condition in the plain syntax of the Mathematics tools, e.g., r &lt;&gt; 0, or null when it cannot be written so.
    /// </summary>
    public string? Relation { get; init; }
}