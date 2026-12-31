using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Worked examples for the formulas for equal or steadily growing payments.
/// </summary>
public static class AnnuityExamples
{
    public static readonly IReadOnlyList<FormulaExample> ALL =
    [
        new()
        {
            Formula = AnnuityFormulas.FUTURE_VALUE,
            Origin = "https://support.microsoft.com/en-us/excel/functions/fv-function",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PAYMENT] = "1000",
                [FinancialVariables.RATE] = "0.12/12",
                [FinancialVariables.PAYMENTS] = "12",
            },
            Expected = 12682.50,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = AnnuityFormulas.DUE_FUTURE_VALUE,
            Origin = "https://en.wikipedia.org/wiki/Annuity",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PAYMENT] = "100",
                [FinancialVariables.RATE] = "0.09/12",
                [FinancialVariables.PAYMENTS] = "7*12",
            },
            Expected = 11730.01,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = AnnuityFormulas.PRESENT_VALUE,
            Origin = "https://support.microsoft.com/en-us/excel/functions/pv-function",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PAYMENT] = "500",
                [FinancialVariables.RATE] = "0.08/12",
                [FinancialVariables.PAYMENTS] = "20*12",
            },
            Expected = 59777.15,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = AnnuityFormulas.DUE_PRESENT_VALUE,
            Origin = "https://openstax.org/books/principles-finance/pages/8-2-annuities",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PAYMENT] = "25000",
                [FinancialVariables.RATE] = "0.08",
                [FinancialVariables.PAYMENTS] = "5",
            },
            Expected = 107803.24,

            // The page rounds the present value factor before it multiplies:
            Tolerance = 0.1,
        },
        new()
        {
            Formula = AnnuityFormulas.PERPETUITY,
            Origin = "https://en.wikipedia.org/wiki/Perpetuity",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PAYMENT] = "3",
                [FinancialVariables.RATE] = "0.06",
            },
            Expected = 50,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = AnnuityFormulas.GROWING_PERPETUITY,
            Origin = "https://openstax.org/books/principles-finance/pages/8-1-perpetuities",
            Values = new Dictionary<FormulaVariable, string>
            {
                [AnnuityFormulas.FIRST_PAYMENT] = "1.75",
                [FinancialVariables.RATE] = "0.058",
                [AnnuityFormulas.PAYMENT_GROWTH] = "0.012",
            },
            Expected = 38.04,
            Tolerance = 0.005,
        },
    ];
}