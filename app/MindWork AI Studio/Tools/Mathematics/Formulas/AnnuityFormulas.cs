namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas for equal or steadily growing payments.
/// </summary>
public static class AnnuityFormulas
{
    public static readonly FormulaVariable FIRST_PAYMENT = new("A", "first payment, due at the end of the first period; after a payment of D today, it is D*(1 + g)");

    public static readonly FormulaVariable PAYMENT_GROWTH = new("g", "growth of the payments per period as a fraction, e.g., 0.02 for 2%");

    public static readonly Formula FUTURE_VALUE = new()
    {
        Id = "annuity_future_value",
        Area = FormulaArea.FINANCE,
        Name = "Future value of an ordinary annuity",
        Description = "What equal payments, each at the end of its period, have grown to right after the last one. When each payment is due at the start of its period, annuity_due_future_value applies.",
        SearchWords = ["savings plan", "regular saving", "payments in arrears", "Rentenendwert", "Endwert einer Rente", "Rentenrechnung", "nachschüssig", "nachschüssige Rente", "Sparplan", "Sparrate", "Ratensparen"],
        Left = "FV",
        Right = "A*((1 + r)^n - 1)/r",
        SolvesFor = FinancialVariables.FUTURE_VALUE,
        Variables = [FinancialVariables.PAYMENT, FinancialVariables.RATE, FinancialVariables.PAYMENTS],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE, FinancialConditions.RATE_NOT_ZERO],
        Related = ["annuity_due_future_value", "annuity_present_value"],
        Sources = [new("Annuity - Wikipedia", "https://en.wikipedia.org/wiki/Annuity")],
    };

    public static readonly Formula DUE_FUTURE_VALUE = new()
    {
        Id = "annuity_due_future_value",
        Area = FormulaArea.FINANCE,
        Name = "Future value of an annuity due",
        Description = "What equal payments, each at the start of its period, have grown to at the end of the last period. Each payment earns interest for one period more than in an ordinary annuity, hence the factor 1 + r.",
        SearchWords = ["savings plan", "regular saving", "payments in advance", "Rentenendwert", "Endwert einer Rente", "Rentenrechnung", "vorschüssig", "vorschüssige Rente", "Sparplan", "Sparrate", "Ratensparen"],
        Left = "FV",
        Right = "A*((1 + r)^n - 1)/r*(1 + r)",
        SolvesFor = FinancialVariables.FUTURE_VALUE,
        Variables = [FinancialVariables.PAYMENT, FinancialVariables.RATE, FinancialVariables.PAYMENTS],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE, FinancialConditions.RATE_NOT_ZERO],
        Related = ["annuity_future_value", "annuity_due_present_value"],
        Sources = [new("Annuity - Wikipedia", "https://en.wikipedia.org/wiki/Annuity")],
    };

    public static readonly Formula PRESENT_VALUE = new()
    {
        Id = "annuity_present_value",
        Area = FormulaArea.FINANCE,
        Name = "Present value of an ordinary annuity",
        Description = "What equal payments, each at the end of its period, are worth at the start of the first period. When each payment is due at the start of its period, annuity_due_present_value applies.",
        SearchWords = ["payments in arrears", "pension", "lease", "Rentenbarwert", "Barwert einer Rente", "Rentenrechnung", "nachschüssig", "nachschüssige Rente", "Auszahlplan", "Leasing"],
        Left = "PV",
        Right = "A*(1 - (1 + r)^(-n))/r",
        SolvesFor = FinancialVariables.PRESENT_VALUE,
        Variables = [FinancialVariables.PAYMENT, FinancialVariables.RATE, FinancialVariables.PAYMENTS],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE, FinancialConditions.RATE_NOT_ZERO],
        Related = ["annuity_due_present_value", "annuity_future_value", "loan_payment"],
        Sources =
        [
            new("Annuity - Wikipedia", "https://en.wikipedia.org/wiki/Annuity"),
            new("Present value - Wikipedia", "https://en.wikipedia.org/wiki/Present_value"),
        ],
    };

    public static readonly Formula DUE_PRESENT_VALUE = new()
    {
        Id = "annuity_due_present_value",
        Area = FormulaArea.FINANCE,
        Name = "Present value of an annuity due",
        Description = "What equal payments, each at the start of its period, are worth when the first one is due, that payment included. Each payment comes one period earlier than in an ordinary annuity, hence the factor 1 + r.",
        SearchWords = ["payments in advance", "pension", "lease", "rent", "Rentenbarwert", "Barwert einer Rente", "Rentenrechnung", "vorschüssig", "vorschüssige Rente", "Auszahlplan", "Leasing"],
        Left = "PV",
        Right = "A*(1 - (1 + r)^(-n))/r*(1 + r)",
        SolvesFor = FinancialVariables.PRESENT_VALUE,
        Variables = [FinancialVariables.PAYMENT, FinancialVariables.RATE, FinancialVariables.PAYMENTS],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE, FinancialConditions.RATE_NOT_ZERO],
        Related = ["annuity_present_value", "annuity_due_future_value"],
        Sources = [new("Annuity - Wikipedia", "https://en.wikipedia.org/wiki/Annuity")],
    };

    public static readonly Formula PERPETUITY = new()
    {
        Id = "perpetuity_present_value",
        Area = FormulaArea.FINANCE,
        Name = "Present value of a perpetuity",
        Description = "What equal payments without an end are worth one period before the first one. When the first payment is due right away, add A.",
        SearchWords = ["perpetual annuity", "endless payments", "endowment", "consol", "ewige Rente", "unendliche Rente", "Stiftungskapital"],
        Left = "PV",
        Right = "A/r",
        SolvesFor = FinancialVariables.PRESENT_VALUE,
        Variables = [FinancialVariables.PAYMENT, FinancialVariables.RATE],
        Conditions =
        [
            new("the rate is positive") { Relation = "r > 0" },
        ],
        Related = ["growing_perpetuity_present_value", "annuity_present_value"],
        Sources = [new("Perpetuity - Wikipedia", "https://en.wikipedia.org/wiki/Perpetuity")],
    };

    public static readonly Formula GROWING_PERPETUITY = new()
    {
        Id = "growing_perpetuity_present_value",
        Area = FormulaArea.FINANCE,
        Name = "Present value of a growing perpetuity",
        Description = "What payments without an end which grow by a constant rate are worth one period before the first one. Known as the Gordon growth model for shares, where the payments are the dividends, and used for the terminal value of a company.",
        SearchWords = ["Gordon growth model", "dividend discount model", "terminal value", "stock valuation", "wachsende ewige Rente", "ewige Rente mit Wachstum", "Gordon-Wachstumsmodell", "Dividendendiskontierungsmodell", "Unternehmensbewertung", "Aktienbewertung"],
        Left = "PV",
        Right = "A/(r - g)",
        SolvesFor = FinancialVariables.PRESENT_VALUE,
        Variables = [FIRST_PAYMENT, FinancialVariables.RATE, PAYMENT_GROWTH],
        Conditions =
        [
            new("the rate is above the growth rate; otherwise, the value has no limit") { Relation = "r > g" },
        ],
        Related = ["perpetuity_present_value"],
        Sources = [new("Time value of money - Wikipedia", "https://en.wikipedia.org/wiki/Time_value_of_money")],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        FUTURE_VALUE,
        DUE_FUTURE_VALUE,
        PRESENT_VALUE,
        DUE_PRESENT_VALUE,
        PERPETUITY,
        GROWING_PERPETUITY,
    ];
}