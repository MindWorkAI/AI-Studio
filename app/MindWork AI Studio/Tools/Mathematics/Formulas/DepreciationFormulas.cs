namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// The formulas for how an asset loses its value over the years.
/// </summary>
/// <remarks>
/// They hold everywhere; what a tax law adds to them stands in the description, by the name of the law.
/// </remarks>
public static class DepreciationFormulas
{
    public static readonly FormulaVariable COST = new("C", "cost of buying or making the asset");

    public static readonly FormulaVariable RESIDUAL_VALUE = new("S", "residual value at the end of the useful life; 0 when nothing is left");

    public static readonly FormulaVariable USEFUL_LIFE = new("n", "useful life in years");

    public static readonly FormulaVariable DEPRECIATION = new("D", "depreciation per year, as an amount of money");

    public static readonly FormulaVariable DEPRECIATION_OF_THE_YEAR = new("D", "depreciation of the year in question, as an amount of money");

    public static readonly FormulaVariable BOOK_VALUE = new("B_t", "book value at the end of year t");

    public static readonly FormulaVariable DEPRECIATION_RATE = new("d", "depreciation rate per year as a fraction of the book value, e.g., 0.2 for 20%");

    public static readonly FormulaVariable YEARS = new("t", "number of years depreciated so far");

    public static readonly FormulaVariable TOTAL_OUTPUT = new("Q", "output over the whole useful life, e.g., units, machine hours, or kilometers");

    public static readonly FormulaVariable OUTPUT_OF_THE_YEAR = new("q", "output of the year in question, in the same unit as Q");

    private static readonly FormulaSource LAW = new("§ 7 EStG Absetzung für Abnutzung oder Substanzverringerung - Gesetze im Internet", "https://www.gesetze-im-internet.de/estg/__7.html") { Language = FormulaSource.GERMAN };

    private static readonly FormulaSource WIKIPEDIA = new("Depreciation - Wikipedia", "https://en.wikipedia.org/wiki/Depreciation");

    public static readonly Formula STRAIGHT_LINE = new()
    {
        Id = "straight_line_depreciation",
        Area = FormulaArea.FINANCE,
        Name = "Straight-line depreciation",
        Description = "Spreads the loss of value evenly over the useful life. The book value after t years is C - D*t. German tax law, § 7 (1) EStG, spreads the whole cost, so S is 0 there, and the first year counts only from the month of the purchase on.",
        SearchWords = ["linear depreciation", "SLN", "amortization of an asset", "lineare Abschreibung", "Abschreibung", "AfA", "Absetzung für Abnutzung", "Abschreibungsbetrag", "Nutzungsdauer", "Wertverlust"],
        Left = "D",
        Right = "(C - S)/n",
        SolvesFor = DEPRECIATION,
        Variables = [COST, RESIDUAL_VALUE, USEFUL_LIFE],
        Conditions =
        [
            new("the useful life is positive") { Relation = "n > 0" },
        ],
        Related = ["declining_balance_book_value", "units_of_production_depreciation"],
        Sources = [WIKIPEDIA, LAW],
    };

    public static readonly Formula DECLINING_BALANCE = new()
    {
        Id = "declining_balance_book_value",
        Area = FormulaArea.FINANCE,
        Name = "Book value with declining-balance depreciation",
        Description = "Every year takes the same share of the book value left, so the value never reaches 0. The depreciation of year t is B_(t-1)*d. German tax law, § 7 (2) EStG, allows it only for movable fixed assets bought or made from July 1, 2025 to December 31, 2027, with a rate of at most three times the straight-line one and at most 30%.",
        SearchWords = ["reducing balance", "double declining balance", "accelerated depreciation", "degressive Abschreibung", "geometrisch-degressive Abschreibung", "Abschreibung", "AfA", "Buchwert", "Restbuchwert", "Restwert"],
        Left = "B_t",
        Right = "C*(1 - d)^t",
        SolvesFor = BOOK_VALUE,
        Variables = [COST, DEPRECIATION_RATE, YEARS],
        Conditions =
        [
            new("the rate is positive") { Relation = "d > 0" },
            new("the rate is below 100%") { Relation = "d < 1" },
        ],
        Related = ["declining_balance_rate", "straight_line_depreciation"],
        Sources = [WIKIPEDIA, LAW],
    };

    public static readonly Formula DECLINING_BALANCE_RATE = new()
    {
        Id = "declining_balance_rate",
        Area = FormulaArea.FINANCE,
        Name = "Rate of declining-balance depreciation",
        Description = "The rate at which declining-balance depreciation leads from the cost to a given residual value at the end of the useful life.",
        SearchWords = ["reducing balance rate", "fixed-declining balance", "degressiver Abschreibungssatz", "degressive Abschreibung", "Abschreibungssatz", "Abschreibungsprozentsatz", "Restwert", "AfA-Satz"],
        Left = "d",
        Right = "1 - (S/C)^(1/n)",
        SolvesFor = DEPRECIATION_RATE,
        Variables = [COST, RESIDUAL_VALUE, USEFUL_LIFE],
        Conditions =
        [
            new("the residual value is positive, since the book value never reaches 0") { Relation = "S > 0" },
            new("the cost is higher than the residual value") { Relation = "C > S" },
        ],
        Related = ["declining_balance_book_value"],
        Sources = [WIKIPEDIA],
    };

    public static readonly Formula UNITS_OF_PRODUCTION = new()
    {
        Id = "units_of_production_depreciation",
        Area = FormulaArea.FINANCE,
        Name = "Units-of-production depreciation",
        Description = "Spreads the loss of value by use instead of time: a year with more output takes more. German tax law, § 7 (1) EStG, allows it for movable fixed assets when there is an economic reason and the output of each year is documented.",
        SearchWords = ["activity depreciation", "depreciation by use", "machine hours", "mileage", "Leistungsabschreibung", "leistungsabhängige Abschreibung", "Abschreibung nach Leistung", "Leistungs-AfA", "Maschinenstunden", "Kilometerleistung"],
        Left = "D",
        Right = "(C - S)/Q*q",
        SolvesFor = DEPRECIATION_OF_THE_YEAR,
        Variables = [COST, RESIDUAL_VALUE, TOTAL_OUTPUT, OUTPUT_OF_THE_YEAR],
        Conditions =
        [
            new("the total output is positive") { Relation = "Q > 0" },
            new("the outputs of all years add up to Q at most"),
        ],
        Related = ["straight_line_depreciation"],
        Sources = [WIKIPEDIA, LAW],
    };

    public static readonly IReadOnlyList<Formula> ALL =
    [
        STRAIGHT_LINE,
        DECLINING_BALANCE,
        DECLINING_BALANCE_RATE,
        UNITS_OF_PRODUCTION,
    ];
}