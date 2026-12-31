using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Worked examples for the formulas for depreciation.
/// </summary>
public static class DepreciationExamples
{
    public static readonly IReadOnlyList<FormulaExample> ALL =
    [
        new()
        {
            Formula = DepreciationFormulas.STRAIGHT_LINE,
            Origin = "https://support.microsoft.com/en-us/excel/functions/sln-function",
            Values = new Dictionary<FormulaVariable, string>
            {
                [DepreciationFormulas.COST] = "30000",
                [DepreciationFormulas.RESIDUAL_VALUE] = "7500",
                [DepreciationFormulas.USEFUL_LIFE] = "10",
            },
            Expected = 2250,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = DepreciationFormulas.DECLINING_BALANCE,
            Origin = "https://en.wikipedia.org/wiki/Depreciation",
            Values = new Dictionary<FormulaVariable, string>
            {
                [DepreciationFormulas.COST] = "1000",
                [DepreciationFormulas.DEPRECIATION_RATE] = "0.4",
                [DepreciationFormulas.YEARS] = "3",
            },
            Expected = 216,
            Tolerance = 0.005,
        },
        new()
        {
            // The page states the depreciation of the first 7 months, 186,083.33, which is 1,000,000*0.319*7/12:
            Formula = DepreciationFormulas.DECLINING_BALANCE_RATE,
            Origin = "https://support.microsoft.com/en-us/excel/functions/db-function",
            Values = new Dictionary<FormulaVariable, string>
            {
                [DepreciationFormulas.COST] = "1000000",
                [DepreciationFormulas.RESIDUAL_VALUE] = "100000",
                [DepreciationFormulas.USEFUL_LIFE] = "6",
            },
            Expected = 0.319,

            // The function rounds the rate to three decimal places:
            Tolerance = 0.0005,
        },
        new()
        {
            Formula = DepreciationFormulas.UNITS_OF_PRODUCTION,
            Origin = "https://en.wikipedia.org/wiki/Depreciation",
            Values = new Dictionary<FormulaVariable, string>
            {
                [DepreciationFormulas.COST] = "70000",
                [DepreciationFormulas.RESIDUAL_VALUE] = "10000",
                [DepreciationFormulas.TOTAL_OUTPUT] = "6000",
                [DepreciationFormulas.OUTPUT_OF_THE_YEAR] = "1000",
            },
            Expected = 10000,
            Tolerance = 0.005,
        },
    ];
}