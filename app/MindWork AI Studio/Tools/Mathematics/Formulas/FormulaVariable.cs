namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// A variable of a formula, and what it stands for.
/// </summary>
/// <remarks>
/// Formulas which mean the same by a variable share one object, see FinancialVariables. Code which computes with a
/// formula names its variables by these objects, see FormulaValues, so a misspelled variable does not compile.<br/><br/>
/// The names i, e, and pi are constants for the Mathematics tools, so no variable can have them. An interest rate is
/// therefore called r.
/// </remarks>
/// <param name="Symbol">The name in the plain syntax of the Mathematics tools, e.g., PV or CF_t.</param>
/// <param name="Meaning">What it stands for, for the model, together with its unit or how to write it. It ends without a period.</param>
public sealed record FormulaVariable(string Symbol, string Meaning)
{
    /// <summary>
    /// For a list of values, the index of the sum which runs over them, e.g., t for CF_t. Null for a single value.
    /// </summary>
    /// <remarks>
    /// The symbol then ends with an underscore and this index. CF_t is one name for the Mathematics tools, not an entry
    /// of a list, so the formula has to be written out before anybody can compute with it, see FormulaExpression.
    /// </remarks>
    public string? Index { get; init; }

    /// <summary>
    /// The name of a single value of the list, e.g., CF_2 for CF_t.
    /// </summary>
    /// <param name="position">The value of the index.</param>
    /// <returns>The name.</returns>
    public string SymbolAt(int position) => this.Index is null
        ? throw new InvalidOperationException($"The variable {this.Symbol} stands for a single value, so it has none at a position.")
        : $"{this.Symbol[..^this.Index.Length]}{position}";
}