using System.Collections.Frozen;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// All formulas which AI Studio brings along.
/// </summary>
/// <remarks>
/// It holds texts only and reads no formula, so it can be used on any thread. See "Formula Book" in
/// documentation/Tools.md.
/// </remarks>
public static class FormulaBook
{
    /// <summary>
    /// The formulas, area by area.
    /// </summary>
    public static readonly IReadOnlyList<Formula> ALL =
    [
        ..InterestFormulas.ALL,
        ..AnnuityFormulas.ALL,
        ..LoanFormulas.ALL,
        ..InvestmentFormulas.ALL,
        ..DepreciationFormulas.ALL,
    ];

    private static readonly FrozenDictionary<string, Formula> BY_ID = ALL.ToFrozenDictionary(formula => formula.Id, StringComparer.Ordinal);

    /// <summary>
    /// Finds a formula by its ID.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <returns>The formula, or null when the book has none with this ID.</returns>
    public static Formula? Find(string id) => BY_ID.GetValueOrDefault(id);
}