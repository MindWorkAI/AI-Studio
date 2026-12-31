namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The variables which several formulas of financial mathematics share.
/// </summary>
public static class FinancialVariables
{
    public static readonly FormulaVariable PRESENT_VALUE = new("PV", "present value: what the money is worth at the start, at t = 0");

    public static readonly FormulaVariable FUTURE_VALUE = new("FV", "future value: what the money is worth at the end of the last period");

    public static readonly FormulaVariable RATE = new("r", "interest rate per period as a fraction, e.g., 0.05 for 5%; for monthly periods, a nominal annual rate divided by 12");

    public static readonly FormulaVariable PERIODS = new("n", "number of periods, e.g., months when the rate is one per month");

    public static readonly FormulaVariable PAYMENT = new("A", "payment per period, the same every time");

    public static readonly FormulaVariable PAYMENTS = new("n", "number of payments, one per period, e.g., 360 for 30 years of monthly payments");

    public static readonly FormulaVariable CASH_FLOW = new("CF_t", "cash flow at the end of period t: positive for money received, negative for money paid; CF_0 is the one at the start, such as the investment")
    {
        Index = "t",
    };

    public static readonly FormulaVariable LAST_PERIOD = new("n", "number of the last period; with CF_0, there are n + 1 cash flows");
}