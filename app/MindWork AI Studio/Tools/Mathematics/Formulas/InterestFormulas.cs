namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas for interest on a single sum.
/// </summary>
public static class InterestFormulas
{
    public static readonly Formula COMPOUND_INTEREST = new()
    {
        Id = "compound_interest",
        Area = FormulaArea.FINANCE,
        Name = "Compound interest",
        Description = "The future value of a single sum with compound interest: the interest of each period is added to the sum and earns interest itself from then on. The interest alone is FV - PV.",
        SearchWords = ["future value of a single sum", "compounding", "savings", "Zinseszins", "Zinseszinsformel", "Zinsen", "Endwert", "Endkapital", "aufzinsen", "Aufzinsung", "Geldanlage"],
        Left = "FV",
        Right = "PV*(1 + r)^n",
        SolvesFor = FinancialVariables.FUTURE_VALUE,
        Variables = [FinancialVariables.PRESENT_VALUE, FinancialVariables.RATE, FinancialVariables.PERIODS],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE],
        Related = ["present_value"],
        Sources = [new("Compound interest - Wikipedia", "https://en.wikipedia.org/wiki/Compound_interest")],
    };

    public static readonly Formula PRESENT_VALUE = new()
    {
        Id = "present_value",
        Area = FormulaArea.FINANCE,
        Name = "Present value of a single sum",
        Description = "What a single sum due in the future is worth today: the sum which grows to it with compound interest.",
        SearchWords = ["PV", "discounting", "discounted value", "Barwert", "Gegenwartswert", "abzinsen", "Abzinsung", "diskontieren", "Diskontierung", "Anfangskapital"],
        Left = "PV",
        Right = "FV/(1 + r)^n",
        SolvesFor = FinancialVariables.PRESENT_VALUE,
        Variables = [FinancialVariables.FUTURE_VALUE, FinancialVariables.RATE, FinancialVariables.PERIODS],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE],
        Related = ["compound_interest", "net_present_value"],
        Sources = [new("Present value - Wikipedia", "https://en.wikipedia.org/wiki/Present_value")],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        COMPOUND_INTEREST,
        PRESENT_VALUE,
    ];
}