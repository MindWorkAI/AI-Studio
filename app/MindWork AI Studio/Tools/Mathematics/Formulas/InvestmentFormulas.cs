using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas which judge an investment by its cash flows.
/// </summary>
public static class InvestmentFormulas
{
    public static readonly FormulaVariable VALUE = new("NPV", "net present value: what the investment gains or loses in total, in money of today");

    public static readonly FormulaVariable DISCOUNT_RATE = new("r", "discount rate per period as a fraction, e.g., 0.1 for 10%");

    public static readonly FormulaVariable ANNUAL_DISCOUNT_RATE = new("r", "discount rate per year as a fraction, e.g., 0.08 for 8%");

    public static readonly FormulaVariable DATED_CASH_FLOW = new("CF_t", "cash flow number t, counted from 0: positive for money received, negative for money paid")
    {
        Index = "t",
    };

    public static readonly FormulaVariable TIME = new("T_t", "time between the first cash flow and cash flow number t in years, e.g., 90/365; T_0 is 0")
    {
        Index = "t",
    };

    public static readonly FormulaVariable LAST_CASH_FLOW = new("n", "number of the last cash flow; counted from 0, there are n + 1 of them");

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
        ComputedBy = [ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID, ToolSelectionRules.CALCULATE_TOOL_ID],
        Related = ["internal_rate_of_return", "net_present_value_of_dates", "present_value"],
        Sources = [new("Net present value - Wikipedia", "https://en.wikipedia.org/wiki/Net_present_value")],
    };

    public static readonly Formula NET_PRESENT_VALUE_OF_DATES = new()
    {
        Id = "net_present_value_of_dates",
        Area = FormulaArea.FINANCE,
        Name = "Net present value of cash flows on any dates",
        Description = "What cash flows are worth on the day of the first one when they do not lie whole periods apart. Their times in years depend on how the days are counted: the functions XNPV and XIRR of spreadsheet programs divide the days since the first cash flow by 365. The internal rate of return of such cash flows is the rate at which this value is 0.",
        SearchWords = ["XNPV", "XIRR", "irregular cash flows", "calendar dates", "day count", "taggenauer Kapitalwert", "unregelmäßige Zahlungen", "XKAPITALWERT", "XINTZINSFUSS"],
        Left = "NPV",
        Right = "sum(CF_t/(1 + r)^T_t, t, 0, n)",
        SolvesFor = VALUE,
        Variables = [DATED_CASH_FLOW, TIME, ANNUAL_DISCOUNT_RATE, LAST_CASH_FLOW],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE],
        ComputedBy = [ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID, ToolSelectionRules.CALCULATE_TOOL_ID],
        Related = ["net_present_value", "internal_rate_of_return"],
        Sources = [new("Internal rate of return (section \"Exact dates of cash flows\") - Wikipedia", "https://en.wikipedia.org/wiki/Internal_rate_of_return")],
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
        ComputedBy = [ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID, ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID],
        Related = ["net_present_value", "net_present_value_of_dates"],
        Sources = [new("Internal rate of return - Wikipedia", "https://en.wikipedia.org/wiki/Internal_rate_of_return")],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        NET_PRESENT_VALUE,
        NET_PRESENT_VALUE_OF_DATES,
        INTERNAL_RATE_OF_RETURN,
    ];
}