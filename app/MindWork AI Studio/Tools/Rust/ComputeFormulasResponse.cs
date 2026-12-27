namespace AIStudio.Tools.Rust;

/// <summary>
/// The results of the formulas of a table, or everything which keeps them from being computed.
/// </summary>
/// <param name="Success">Whether the runtime could check the table. There may be issues all the same.</param>
/// <param name="Message">Why it could not, for the log.</param>
/// <param name="Issues">What is wrong with the formulas or with the names of the input values. With any issue, there are no results.</param>
/// <param name="Results">One result for each formula, row by row.</param>
/// <param name="InputNames">The names of the input values as the formulas in the file use them, in the order of the request.</param>
public sealed record ComputeFormulasResponse(bool Success, string Message, IReadOnlyList<FormulaIssue> Issues, IReadOnlyList<FormulaResult> Results, IReadOnlyList<string> InputNames)
{
    /// <summary>
    /// The answer when the runtime could not be asked.
    /// </summary>
    /// <param name="message">Why it could not.</param>
    public static ComputeFormulasResponse Failed(string message) => new(false, message, [], [], []);
}