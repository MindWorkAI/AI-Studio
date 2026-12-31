namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas for a loan which equal payments pay off.
/// </summary>
public static class LoanFormulas
{
    public static readonly FormulaVariable LOAN = new("PV", "loan amount at the start");

    public static readonly FormulaVariable BALANCE = new("B_t", "outstanding balance right after payment t");

    public static readonly FormulaVariable PAYMENTS_MADE = new("t", "number of payments made so far, e.g., 24 after two years of monthly payments");

    public static readonly Formula PAYMENT = new()
    {
        Id = "loan_payment",
        Area = FormulaArea.FINANCE,
        Name = "Payment of an annuity loan",
        Description = "The constant payment at the end of each period which pays off a loan with n payments, e.g., a mortgage. Each payment covers the interest on the balance, and the rest of it repays the loan, so the share of the interest falls from payment to payment.",
        SearchWords = ["loan", "mortgage", "installment", "PMT", "amortization", "monthly payment", "Annuität", "Annuitätendarlehen", "Kredit", "Kreditrate", "Darlehen", "Monatsrate", "Tilgung", "Baufinanzierung", "Hypothek"],
        Left = "A",
        Right = "PV*r/(1 - (1 + r)^(-n))",
        SolvesFor = FinancialVariables.PAYMENT,
        Variables = [LOAN, FinancialVariables.RATE, FinancialVariables.PAYMENTS],
        Conditions =
        [
            FinancialConditions.RATE_ABOVE_MINUS_ONE,
            new("the rate is not 0; without interest, the payment is PV/n") { Relation = "r <> 0" },
        ],
        Related = ["outstanding_balance", "number_of_payments", "annuity_present_value"],
        Sources =
        [
            new("Mortgage calculator - Wikipedia", "https://en.wikipedia.org/wiki/Mortgage_calculator"),
            new("Annuitätendarlehen – Wikipedia", "https://de.wikipedia.org/wiki/Annuit%C3%A4tendarlehen") { Language = FormulaSource.GERMAN },
        ],
    };

    public static readonly Formula NUMBER_OF_PAYMENTS = new()
    {
        Id = "number_of_payments",
        Area = FormulaArea.FINANCE,
        Name = "Number of payments of an annuity loan",
        Description = "How many payments of a given amount pay off a loan, each at the end of its period. The result is rarely a whole number: rounded up, it counts all payments, and the last one is lower.",
        SearchWords = ["loan term", "NPER", "payoff time", "time to pay off a loan", "Laufzeit", "Kreditlaufzeit", "Tilgungsdauer", "Anzahl der Raten", "Kredit", "Darlehen"],
        Left = "n",
        Right = "-ln(1 - PV*r/A)/ln(1 + r)",
        SolvesFor = FinancialVariables.PAYMENTS,
        Variables = [LOAN, FinancialVariables.RATE, FinancialVariables.PAYMENT],
        Conditions =
        [
            new("the rate is positive; without interest, the number is PV/A") { Relation = "r > 0" },
            new("the payment is higher than the interest of the first period; otherwise, the loan is never paid off") { Relation = "A > PV*r" },
        ],
        Related = ["loan_payment", "outstanding_balance"],
        Sources = [new("Annuitätendarlehen – Wikipedia", "https://de.wikipedia.org/wiki/Annuit%C3%A4tendarlehen") { Language = FormulaSource.GERMAN }],
    };

    public static readonly Formula OUTSTANDING_BALANCE = new()
    {
        Id = "outstanding_balance",
        Area = FormulaArea.FINANCE,
        Name = "Outstanding balance of a loan",
        Description = "What is left to repay right after payment t of a loan with equal payments at the end of each period. The interest within payment t is r times the balance before it, and the rest of the payment repays the loan.",
        SearchWords = ["remaining balance", "loan", "mortgage", "amortization schedule", "principal", "Restschuld", "Restsaldo", "Tilgungsplan", "Tilgungsanteil", "Zinsanteil", "Zinsbindung", "Kredit", "Darlehen"],
        Left = "B_t",
        Right = "PV*(1 + r)^t - A*((1 + r)^t - 1)/r",
        SolvesFor = BALANCE,
        Variables = [LOAN, FinancialVariables.RATE, FinancialVariables.PAYMENT, PAYMENTS_MADE],
        Conditions =
        [
            FinancialConditions.RATE_ABOVE_MINUS_ONE,
            new("the rate is not 0; without interest, the balance is PV - A*t") { Relation = "r <> 0" },
            new("the loan is not paid off before payment t"),
        ],
        Related = ["loan_payment", "number_of_payments"],
        Sources =
        [
            new("Amortization calculator - Wikipedia", "https://en.wikipedia.org/wiki/Amortization_calculator"),
            new("Annuitätendarlehen – Wikipedia", "https://de.wikipedia.org/wiki/Annuit%C3%A4tendarlehen") { Language = FormulaSource.GERMAN },
        ],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        PAYMENT,
        NUMBER_OF_PAYMENTS,
        OUTSTANDING_BALANCE,
    ];
}