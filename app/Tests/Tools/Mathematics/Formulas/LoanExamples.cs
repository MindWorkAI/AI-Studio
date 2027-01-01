using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Worked examples for the formulas for a loan.
/// </summary>
public static class LoanExamples
{
    /// <summary>
    /// The loan with which the documentation of Excel explains CUMPRINC, after its first payment. The page states the
    /// principal of 68.27827118 which this payment repays.
    /// </summary>
    public static readonly FormulaExample OUTSTANDING_BALANCE = new()
    {
        Formula = LoanFormulas.OUTSTANDING_BALANCE,
        Origin = "https://support.microsoft.com/en-us/excel/functions/cumprinc-function",
        Values = new Dictionary<FormulaVariable, string>
        {
            [LoanFormulas.LOAN] = "125000",
            [FinancialVariables.RATE] = "0.09/12",
            [FinancialVariables.PAYMENT] = "125000*(0.09/12)/(1 - (1 + 0.09/12)^(-360))",
            [LoanFormulas.PAYMENTS_MADE] = "1",
        },
        Expected = 125000 - 68.27827118,
        Tolerance = 0.00000001,
    };

    public static readonly IReadOnlyList<FormulaExample> ALL =
    [
        new()
        {
            Formula = LoanFormulas.PAYMENT,
            Origin = "https://en.wikipedia.org/wiki/Mortgage_calculator",
            Values = new Dictionary<FormulaVariable, string>
            {
                [LoanFormulas.LOAN] = "200000",
                [FinancialVariables.RATE] = "0.065/12",
                [FinancialVariables.PAYMENTS] = "30*12",
            },
            Expected = 1264.14,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = LoanFormulas.PAYMENT_DUE,
            Origin = "https://support.microsoft.com/en-us/office/pmt-function-0214da64-9a63-4996-bc20-214433fa6441",
            Values = new Dictionary<FormulaVariable, string>
            {
                [LoanFormulas.LOAN] = "10000",
                [FinancialVariables.RATE] = "0.08/12",
                [FinancialVariables.PAYMENTS] = "10",
            },
            Expected = 1030.16,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = LoanFormulas.PAYMENT_FROM_INITIAL_REPAYMENT,
            Origin = "https://www.finanz.de/finanzierung/tilgung/",
            Values = new Dictionary<FormulaVariable, string>
            {
                [LoanFormulas.LOAN] = "300000",
                [InterestFormulas.NOMINAL_RATE] = "0.04",
                [LoanFormulas.INITIAL_REPAYMENT] = "0.02",
                [LoanFormulas.PAYMENTS_PER_YEAR] = "12",
            },
            Expected = 1500,
            Tolerance = 0.005,
        },
        new()
        {
            Formula = LoanFormulas.NUMBER_OF_PAYMENTS,
            Origin = "https://de.wikipedia.org/wiki/Annuit%C3%A4tendarlehen",
            Values = new Dictionary<FormulaVariable, string>
            {
                [LoanFormulas.LOAN] = "20000",
                [FinancialVariables.RATE] = "0.03",
                [FinancialVariables.PAYMENT] = "4367.09",
            },
            Expected = 5,

            // The payment is rounded to cents:
            Tolerance = 0.00001,
        },
        OUTSTANDING_BALANCE,
    ];
}