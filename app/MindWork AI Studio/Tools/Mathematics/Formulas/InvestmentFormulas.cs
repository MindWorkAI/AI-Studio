namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas which judge an investment by its cash flows.
/// </summary>
public static class InvestmentFormulas
{
    private static readonly FormulaVariable NET_PRESENT_VALUE_RESULT = new("NPV", "net present value: what the investment gains or loses in total, in money of today");

    public static readonly FormulaVariable DISCOUNT_RATE = new("r", "discount rate per period as a fraction, e.g., 0.1 for 10%");

    public static readonly Formula NET_PRESENT_VALUE = new()
    {
        Id = "net_present_value",
        Area = FormulaArea.FINANCE,
        Name = "Net present value",
        Description = "The present values of all cash flows of an investment, added up. Above 0, the investment earns more than the discount rate. The first cash flow is due at t = 0 and is not discounted; the function NPV of spreadsheet programs discounts its first value by one period already, so there, CF_0 is added outside the function.",
        SearchWords = ["NPV", "NPW", "discounted cash flow", "DCF", "investment appraisal", "Kapitalwert", "Kapitalwertmethode", "Nettobarwert", "Investitionsrechnung"],
        Left = "NPV",
        Right = "sum(CF_t/(1 + r)^t, t, 0, n)",
        SolvesFor = NET_PRESENT_VALUE_RESULT,
        Variables = [FinancialVariables.CASH_FLOW, DISCOUNT_RATE, FinancialVariables.LAST_PERIOD],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE],
        Related = ["present_value"],
        Sources = [new("Net present value - Wikipedia", "https://en.wikipedia.org/wiki/Net_present_value")],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        NET_PRESENT_VALUE,
    ];
}