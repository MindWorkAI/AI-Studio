using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Worked examples for the formulas for interest on a single sum.
/// </summary>
public static class InterestExamples
{
    public static readonly IReadOnlyList<FormulaExample> ALL =
    [
        new()
        {
            Formula = InterestFormulas.COMPOUND_INTEREST,
            Origin = "https://en.wikipedia.org/wiki/Compound_interest",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PRESENT_VALUE] = "1000",
                [FinancialVariables.RATE] = "0.05",
                [FinancialVariables.PERIODS] = "2",
            },
            Expected = 1102.50,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = InterestFormulas.PRESENT_VALUE,
            Origin = "https://en.wikipedia.org/wiki/Present_value",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.FUTURE_VALUE] = "1000",
                [FinancialVariables.RATE] = "0.1",
                [FinancialVariables.PERIODS] = "5",
            },
            Expected = 620.92,
            Tolerance = 0.005,
        },
    ];
}