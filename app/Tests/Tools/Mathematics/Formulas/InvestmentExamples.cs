using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Worked examples for the formulas which judge an investment.
/// </summary>
public static class InvestmentExamples
{
    public static readonly IReadOnlyList<FormulaExample> ALL =
    [
        new()
        {
            Formula = InvestmentFormulas.NET_PRESENT_VALUE,
            Origin = "https://en.wikipedia.org/wiki/Net_present_value",
            Values = new Dictionary<FormulaVariable, string>
            {
                [InvestmentFormulas.DISCOUNT_RATE] = "0.1",
            },
            Lists = new Dictionary<FormulaVariable, IReadOnlyList<string>>
            {
                [FinancialVariables.CASH_FLOW] = ["-100000", ..Enumerable.Repeat("10000", 12)],
            },
            Expected = -31863.09,

            // The page rounds the present value of each of the twelve years to cents before it adds them up:
            Tolerance = 0.06,
        },
        new()
        {
            Formula = InvestmentFormulas.INTERNAL_RATE_OF_RETURN,
            Origin = "https://en.wikipedia.org/wiki/Internal_rate_of_return",
            Lists = new Dictionary<FormulaVariable, IReadOnlyList<string>>
            {
                [FinancialVariables.CASH_FLOW] = ["-123400", "36200", "54800", "48100"],
            },
            Expected = 0.0596,
            Tolerance = 0.00005,
        },
    ];
}