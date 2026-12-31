namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas for interest on a single sum, and for comparing rates.
/// </summary>
public static class InterestFormulas
{
    public static readonly FormulaVariable ANNUAL_RATE = new("r", "interest rate per year as a fraction, e.g., 0.05 for 5%");

    public static readonly FormulaVariable YEARS = new("t", "time in years: months divided by 12, or days divided by the days per year which the contract names, such as 360 or 365");

    public static readonly FormulaVariable EFFECTIVE_RATE = new("r_eff", "effective annual rate as a fraction: what a whole year yields or costs, compounding included");

    public static readonly FormulaVariable NOMINAL_RATE = new("r_nom", "nominal annual rate as a fraction: the rate per period times m");

    public static readonly FormulaVariable PERIODS_PER_YEAR = new("m", "compounding periods per year, e.g., 12 for monthly interest");

    public static readonly FormulaVariable REAL_RATE = new("r_real", "real rate as a fraction: the growth of the purchasing power");

    public static readonly FormulaVariable RATE_BEFORE_INFLATION = new("r_nom", "nominal rate as a fraction, before inflation");

    public static readonly FormulaVariable INFLATION_RATE = new("r_infl", "inflation rate over the same time as a fraction");

    public static readonly FormulaVariable GROWTH_RATE = new("CAGR", "growth rate per year as a fraction");

    public static readonly FormulaVariable START_VALUE = new("V_0", "value at the start");

    public static readonly FormulaVariable END_VALUE = new("V_n", "value at the end");

    public static readonly FormulaVariable YEARS_OF_GROWTH = new("n", "years between the two values, not the number of values: from 2020 to 2025, n is 5");

    public static readonly Formula SIMPLE_INTEREST = new()
    {
        Id = "simple_interest",
        Area = FormulaArea.FINANCE,
        Name = "Simple interest",
        Description = "The future value of a single sum with simple interest: the interest is never added to the sum, so it earns none itself. Common for less than one year. The interest alone is PV*r*t.",
        SearchWords = ["interest without compounding", "day count", "einfache Verzinsung", "einfache Zinsen", "lineare Verzinsung", "unterjährige Verzinsung", "Tageszinsen", "Zinstage"],
        Left = "FV",
        Right = "PV*(1 + r*t)",
        SolvesFor = FinancialVariables.FUTURE_VALUE,
        Variables = [FinancialVariables.PRESENT_VALUE, ANNUAL_RATE, YEARS],
        Related = ["compound_interest"],
        Sources = [new("Interest - Wikipedia", "https://en.wikipedia.org/wiki/Interest")],
    };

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
        Related = ["present_value", "simple_interest", "annuity_future_value"],
        Sources = [new("Compound interest - Wikipedia", "https://en.wikipedia.org/wiki/Compound_interest")],
    };

    public static readonly Formula PRESENT_VALUE = new()
    {
        Id = "present_value",
        Area = FormulaArea.FINANCE,
        Name = "Present value of a single sum",
        Description = "What a single sum due in the future is worth today: the sum which grows to it with compound interest.",
        SearchWords = ["PV", "time value of money", "discounting", "discounted value", "Barwert", "Gegenwartswert", "abzinsen", "Abzinsung", "diskontieren", "Diskontierung", "Anfangskapital"],
        Left = "PV",
        Right = "FV/(1 + r)^n",
        SolvesFor = FinancialVariables.PRESENT_VALUE,
        Variables = [FinancialVariables.FUTURE_VALUE, FinancialVariables.RATE, FinancialVariables.PERIODS],
        Conditions = [FinancialConditions.RATE_ABOVE_MINUS_ONE],
        Related = ["compound_interest", "annuity_present_value", "net_present_value"],
        Sources = [new("Present value - Wikipedia", "https://en.wikipedia.org/wiki/Present_value")],
    };

    public static readonly Formula CONTINUOUS_COMPOUNDING = new()
    {
        Id = "continuous_compounding",
        Area = FormulaArea.FINANCE,
        Name = "Continuous compounding",
        Description = "The future value of a single sum when interest is added at every moment: the limit of compound interest with ever shorter periods. A model for prices and growth; bank accounts compound per day, month, or year.",
        SearchWords = ["continuously compounded interest", "force of interest", "exponential growth", "stetige Verzinsung", "kontinuierliche Verzinsung", "Zinsintensität", "exponentielles Wachstum"],
        Left = "FV",
        Right = "PV*e^(r*t)",
        SolvesFor = FinancialVariables.FUTURE_VALUE,
        Variables = [FinancialVariables.PRESENT_VALUE, ANNUAL_RATE, YEARS],
        Related = ["compound_interest", "effective_annual_rate"],
        Sources = [new("Compound interest - Wikipedia", "https://en.wikipedia.org/wiki/Compound_interest")],
    };

    public static readonly Formula EFFECTIVE_ANNUAL_RATE = new()
    {
        Id = "effective_annual_rate",
        Area = FormulaArea.FINANCE,
        Name = "Effective annual rate",
        Description = "What a nominal annual rate amounts to over a year when interest is added several times a year. It makes rates with different periods comparable. It knows no fees, so the effective rate which a lender has to state for a loan may be higher.",
        SearchWords = ["EAR", "effective interest rate", "annual percentage yield", "APY", "effektiver Jahreszins", "Effektivzins", "Effektivzinssatz", "unterjährige Verzinsung", "monatliche Verzinsung"],
        Left = "r_eff",
        Right = "(1 + r_nom/m)^m - 1",
        SolvesFor = EFFECTIVE_RATE,
        Variables = [NOMINAL_RATE, PERIODS_PER_YEAR],
        Conditions =
        [
            new("the rate per period is above -100%") { Relation = "r_nom/m > -1" },
        ],
        Related = ["nominal_annual_rate", "compound_interest"],
        Sources = [new("Effective interest rate - Wikipedia", "https://en.wikipedia.org/wiki/Effective_interest_rate")],
    };

    public static readonly Formula NOMINAL_ANNUAL_RATE = new()
    {
        Id = "nominal_annual_rate",
        Area = FormulaArea.FINANCE,
        Name = "Nominal annual rate",
        Description = "The nominal annual rate which gives an effective annual rate when interest is added m times a year. Divided by m, it is the rate per period, e.g., the monthly rate which matches a yearly one.",
        SearchWords = ["nominal interest rate", "stated rate", "equivalent rate", "monthly rate", "nomineller Jahreszins", "Nominalzins", "Nominalzinssatz", "konformer Zinssatz", "Monatszins"],
        Left = "r_nom",
        Right = "m*((1 + r_eff)^(1/m) - 1)",
        SolvesFor = NOMINAL_RATE,
        Variables = [EFFECTIVE_RATE, PERIODS_PER_YEAR],
        Conditions =
        [
            new("the effective rate is above -100%") { Relation = "r_eff > -1" },
        ],
        Related = ["effective_annual_rate"],
        Sources = [new("Compound interest - Wikipedia", "https://en.wikipedia.org/wiki/Compound_interest")],
    };

    public static readonly Formula REAL_INTEREST_RATE = new()
    {
        Id = "real_interest_rate",
        Area = FormulaArea.FINANCE,
        Name = "Real interest rate (Fisher equation)",
        Description = "What is left of a nominal rate after inflation. The shortcut r_nom - r_infl is only close while both rates are small.",
        SearchWords = ["Fisher equation", "inflation", "purchasing power", "real return", "Realzins", "Realverzinsung", "reale Rendite", "Fisher-Gleichung", "Kaufkraft"],
        Left = "r_real",
        Right = "(1 + r_nom)/(1 + r_infl) - 1",
        SolvesFor = REAL_RATE,
        Variables = [RATE_BEFORE_INFLATION, INFLATION_RATE],
        Conditions =
        [
            new("the inflation rate is above -100%") { Relation = "r_infl > -1" },
        ],
        Sources =
        [
            new("Fisher equation - Wikipedia", "https://en.wikipedia.org/wiki/Fisher_equation"),
            new("Real interest rate - Wikipedia", "https://en.wikipedia.org/wiki/Real_interest_rate"),
        ],
    };

    public static readonly Formula COMPOUND_ANNUAL_GROWTH_RATE = new()
    {
        Id = "compound_annual_growth_rate",
        Area = FormulaArea.FINANCE,
        Name = "Compound annual growth rate",
        Description = "The constant rate per year which leads from the first value to the last one, e.g., for revenue, a portfolio, or a gross domestic product. It is not the average of the yearly rates, and it hides the ups and downs in between.",
        SearchWords = ["CAGR", "average annual growth", "annualized return", "geometric mean", "jährliche Wachstumsrate", "durchschnittliches Wachstum", "mittlere Wachstumsrate", "annualisierte Rendite", "Wertentwicklung"],
        Left = "CAGR",
        Right = "(V_n/V_0)^(1/n) - 1",
        SolvesFor = GROWTH_RATE,
        Variables = [START_VALUE, END_VALUE, YEARS_OF_GROWTH],
        Conditions =
        [
            new("the value at the start is positive") { Relation = "V_0 > 0" },
            new("the value at the end is not negative") { Relation = "V_n >= 0" },
        ],
        Related = ["compound_interest"],
        Sources =
        [
            new("Compound annual growth rate - Wikipedia", "https://en.wikipedia.org/wiki/Compound_annual_growth_rate"),
            new("How is average annual growth calculated? - U.S. Bureau of Economic Analysis (BEA)", "https://www.bea.gov/help/faq/463"),
        ],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        SIMPLE_INTEREST,
        COMPOUND_INTEREST,
        PRESENT_VALUE,
        CONTINUOUS_COMPOUNDING,
        EFFECTIVE_ANNUAL_RATE,
        NOMINAL_ANNUAL_RATE,
        REAL_INTEREST_RATE,
        COMPOUND_ANNUAL_GROWTH_RATE,
    ];
}