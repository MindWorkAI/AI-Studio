using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Worked examples for the formulas for interest on a single sum, and for comparing rates.
/// </summary>
public static class InterestExamples
{
    public static readonly IReadOnlyList<FormulaExample> ALL =
    [
        new()
        {
            // The page states the interest of 81.19 alone:
            Formula = InterestFormulas.SIMPLE_INTEREST,
            Origin = "https://en.wikipedia.org/wiki/Interest",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PRESENT_VALUE] = "2500",
                [InterestFormulas.ANNUAL_RATE] = "0.1299",
                [InterestFormulas.YEARS] = "3/12",
            },
            Expected = 2581.19,
            Tolerance = 0.005,
        },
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
        new()
        {
            // The page states the effective rate of 16.183% for a nominal one of 15%:
            Formula = InterestFormulas.CONTINUOUS_COMPOUNDING,
            Origin = "https://en.wikipedia.org/wiki/Compound_interest",
            Values = new Dictionary<FormulaVariable, string>
            {
                [FinancialVariables.PRESENT_VALUE] = "1",
                [InterestFormulas.ANNUAL_RATE] = "0.15",
                [InterestFormulas.YEARS] = "1",
            },
            Expected = 1.16183,
            Tolerance = 0.000005,
        },
        new()
        {
            Formula = InterestFormulas.EFFECTIVE_ANNUAL_RATE,
            Origin = "https://support.microsoft.com/en-us/excel/functions/effect-function",
            Values = new Dictionary<FormulaVariable, string>
            {
                [InterestFormulas.NOMINAL_RATE] = "0.0525",
                [InterestFormulas.PERIODS_PER_YEAR] = "4",
            },
            Expected = 0.0535427,
            Tolerance = 0.00000005,
        },
        new()
        {
            Formula = InterestFormulas.NOMINAL_ANNUAL_RATE,
            Origin = "https://support.microsoft.com/en-us/excel/functions/nominal-function",
            Values = new Dictionary<FormulaVariable, string>
            {
                [InterestFormulas.EFFECTIVE_RATE] = "0.053543",
                [InterestFormulas.PERIODS_PER_YEAR] = "4",
            },
            Expected = 0.05250032,
            Tolerance = 0.000000005,
        },
        new()
        {
            Formula = InterestFormulas.REAL_INTEREST_RATE,
            Origin = "https://en.wikipedia.org/wiki/Real_interest_rate",
            Values = new Dictionary<FormulaVariable, string>
            {
                [InterestFormulas.RATE_BEFORE_INFLATION] = "0.02",
                [InterestFormulas.INFLATION_RATE] = "0.1",
            },
            Expected = -0.0727,
            Tolerance = 0.00005,
        },
        new()
        {
            Formula = InterestFormulas.COMPOUND_ANNUAL_GROWTH_RATE,
            Origin = "https://support.microsoft.com/en-us/excel/functions/rri-function",
            Values = new Dictionary<FormulaVariable, string>
            {
                [InterestFormulas.START_VALUE] = "10000",
                [InterestFormulas.END_VALUE] = "11000",
                [InterestFormulas.YEARS_OF_GROWTH] = "96",
            },
            Expected = 0.0009933,
            Tolerance = 0.00000005,
        },
    ];
}