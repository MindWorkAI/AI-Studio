using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas which judge an investment by its cash flows.
/// </summary>
public static class InvestmentFormulas
{
    public static readonly FormulaVariable VALUE = new("NPV", "net present value: what the investment gains or loses in total, in money of today");

    public static readonly FormulaVariable DISCOUNT_RATE = new("r", "discount rate per period as a fraction, e.g., 0.1 for 10%");

    public static readonly FormulaVariable INTERNAL_RATE = new("r", "internal rate of return per period as a fraction; for monthly periods, (1 + r)^12 - 1 is the yearly one");

    public static readonly Formula NET_PRESENT_VALUE = new()
    {
        Id = "net_present_value",
        Area = FormulaArea.FINANCE,
        Name = "Net present value",
        Description = "The present values of all cash flows of an investment, added up. Above 0, the investment earns more than the discount rate. The first cash flow is due at t = 0 and is not discounted; the function NPV of spreadsheet programs discounts its first value by one period already, so there, CF_0 is added outside the function.",
        SearchWords = ["NPV", "NPW", "discounted cash flow", "DCF", "investment appraisal", "Kapitalwert", "Kapitalwertmethode", "Nettobarwert", "Investitionsrechnung"],
        Left = "NPV",
        Right = "sum(CF_t/(1 + r)^t, t, 0, n)",
        SolvesFor = VALUE,
        Variables = [FinancialVariables.CASH_FLOW, DISCOUNT_RATE, FinancialVariables.LAST_PERIOD],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE],
        Related = ["internal_rate_of_return", "present_value"],
        Sources = [new("Net present value - Wikipedia", "https://en.wikipedia.org/wiki/Net_present_value")],
    };

    public static readonly Formula INTERNAL_RATE_OF_RETURN = new()
    {
        Id = "internal_rate_of_return",
        Area = FormulaArea.FINANCE,
        Name = "Internal rate of return",
        Description = "The discount rate at which the net present value of an investment is 0. There is no direct formula for it: the equation has to be written out for the cash flows and solved for r. Of the solutions, only a real one above -1 is a rate of return.",
        SearchWords = ["IRR", "yield", "rate of return", "return on investment", "interner Zinsfuß", "interner Zinssatz", "interne Rendite", "Interne-Zinsfuß-Methode", "Effektivverzinsung", "Rendite", "Investitionsrechnung"],
        Left = "sum(CF_t/(1 + r)^t, t, 0, n)",
        Right = "0",
        SolvesFor = INTERNAL_RATE,
        Variables = [FinancialVariables.CASH_FLOW, FinancialVariables.LAST_PERIOD],
        Conditions =
        [
            FinancialConditions.RATE_ABOVE_MINUS_ONE,
            new("the cash flows change their sign exactly once; with more changes, several rates may solve the equation, or none"),
        ],
        ComputedBy = [ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID],
        Related = ["net_present_value"],
        Sources = [new("Internal rate of return - Wikipedia", "https://en.wikipedia.org/wiki/Internal_rate_of_return")],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        NET_PRESENT_VALUE,
        INTERNAL_RATE_OF_RETURN,
    ];
}