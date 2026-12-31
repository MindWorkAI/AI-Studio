namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// What the formula book says about its areas.
/// </summary>
public static class FormulaAreaExtensions
{
    /// <param name="area">The area.</param>
    extension(FormulaArea area)
    {
        /// <summary>
        /// The area and what it covers, for the model, so that it knows what to look up.
        /// </summary>
        public string Topics => area switch
        {
            FormulaArea.FINANCE => "finance (interest, annuities, loans, investments, and depreciation)",
            _ => throw new ArgumentOutOfRangeException(nameof(area), area, "This area has no topics yet."),
        };
    }
}