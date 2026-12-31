namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The conditions which several formulas of financial mathematics share.
/// </summary>
public static class FinancialConditions
{
    public static readonly FormulaCondition RATE_ABOVE_MINUS_ONE = new("the rate is above -100%")
    {
        Relation = "r > -1",
    };

    public static readonly FormulaCondition RATE_NOT_ZERO = new("the rate is not 0; without interest, the payments simply add up to A*n")
    {
        Relation = "r <> 0",
    };
}