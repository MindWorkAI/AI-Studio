using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Computes the depreciation schedule of an asset, year by year.
/// </summary>
/// <remarks>
/// A year never takes more than what leads to the residual value, and where the amounts have to lead there, the last year
/// takes exactly the rest, although every amount before was rounded.<br/><br/>
/// Use it inside a computation of MathComputationService.
/// </remarks>
/// <param name="terms">The terms.</param>
public sealed class DepreciationSchedule(DepreciationTerms terms)
{
    public const int MONTHS_PER_YEAR = 12;

    /// <summary>
    /// How many digits an amount without rounding has, far more than any result returns.
    /// </summary>
    private const int DIGITS = 60;

    /// <summary>
    /// The precision of every step; null when the amounts are rounded, since every step is exact then.
    /// </summary>
    private readonly EContext? context = terms.Decimals is null ? PrecisionContexts.Of(DIGITS) : null;

    /// <summary>
    /// Whether the residual value determines the rate, which then leads there when every year is a full one.
    /// </summary>
    private readonly bool leadsToResidualValue = terms is { Method: DepreciationMethod.DECLINING_BALANCE, Rate: null, MonthsInFirstYear: MONTHS_PER_YEAR } && terms.UsefulLifeInMonths % MONTHS_PER_YEAR is 0;

    /// <summary>
    /// Computes the schedule.
    /// </summary>
    /// <returns>The schedule.</returns>
    public DepreciationPlan Compute()
    {
        var steps = new DepreciationSteps<EDecimal>((left, right) => left.Subtract(right, this.context), (left, right) => left.Multiply(right, this.context), this.Divide);
        if (terms.Method is DepreciationMethod.UNITS_OF_PRODUCTION)
            return new(terms, null, this.ComputeByOutput(steps));

        var rate = terms.Method.HasRate ? terms.Rate ?? this.ComputeRate() : null;
        return new(terms, rate, this.ComputeByTime(steps, rate));
    }

    private List<DepreciationYear> ComputeByOutput(DepreciationSteps<EDecimal> steps)
    {
        var years = new List<DepreciationYear>();
        var bookValue = terms.Cost;
        var outputLeft = terms.TotalOutput;
        foreach (var output in terms.Outputs)
        {
            outputLeft = outputLeft.Subtract(output);
            EDecimal? amount = outputLeft.Sign > 0 ? steps.EvenShare(terms.Cost, terms.ResidualValue, output, terms.TotalOutput) : null;
            years.Add(this.Next(years.Count + 1, MONTHS_PER_YEAR, bookValue, amount, false));
            bookValue = years[^1].ClosingValue;
        }

        return years;
    }

    private List<DepreciationYear> ComputeByTime(DepreciationSteps<EDecimal> steps, EDecimal? rate)
    {
        var years = new List<DepreciationYear>();
        var bookValue = terms.Cost;
        var monthsLeft = terms.UsefulLifeInMonths;

        // An even share is a part of what is left when the even years begin:
        var valueToSpread = bookValue;
        var monthsToSpreadOver = monthsLeft;
        var isStraightLine = rate is null;
        while (monthsLeft > 0)
        {
            var months = Math.Min(monthsLeft, years.Count is 0 ? terms.MonthsInFirstYear : MONTHS_PER_YEAR);
            if (!isStraightLine && terms.Method is DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE && this.TakesMoreWhenSpread(bookValue, rate!, monthsLeft))
            {
                isStraightLine = true;
                valueToSpread = bookValue;
                monthsToSpreadOver = monthsLeft;
            }

            var takesTheRest = months == monthsLeft && (isStraightLine || this.leadsToResidualValue);
            EDecimal? amount = takesTheRest ? null : isStraightLine
                ? steps.EvenShare(valueToSpread, terms.ResidualValue, EDecimal.FromInt32(months), EDecimal.FromInt32(monthsToSpreadOver))
                : steps.ShareOfBookValue(bookValue, rate!, EDecimal.FromInt32(months), EDecimal.FromInt32(MONTHS_PER_YEAR));

            years.Add(this.Next(years.Count + 1, months, bookValue, amount, isStraightLine));
            bookValue = years[^1].ClosingValue;
            monthsLeft -= months;
        }

        return years;
    }

    /// <summary>
    /// Adds a year.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <param name="months">How many of its months count.</param>
    /// <param name="bookValue">The book value at its start.</param>
    /// <param name="amount">What it takes; null for everything which is left.</param>
    /// <param name="isStraightLine">Whether it takes an even share by time.</param>
    private DepreciationYear Next(int number, int months, EDecimal bookValue, EDecimal? amount, bool isStraightLine)
    {
        var rest = bookValue.Subtract(terms.ResidualValue, this.context);
        var taken = amount is null ? rest : EDecimal.Min(amount, rest);
        return new(number, months, bookValue, taken, bookValue.Subtract(taken, this.context), isStraightLine);
    }

    /// <summary>
    /// The rate at which the book value declines to the residual value, from the formula book.
    /// </summary>
    private EDecimal ComputeRate()
    {
        var values = new FormulaValues()
            .Set(DepreciationFormulas.COST, Entity.Number.Real.Create(terms.Cost))
            .Set(DepreciationFormulas.RESIDUAL_VALUE, Entity.Number.Real.Create(terms.ResidualValue))
            .Set(DepreciationFormulas.USEFUL_LIFE, (Entity)terms.UsefulLifeInMonths / MONTHS_PER_YEAR);

        return NumericEvaluator.EvaluateAt(FormulaExpression.Read(DepreciationFormulas.DECLINING_BALANCE_RATE).With(values).Right, DIGITS).RealPart.EDecimal;
    }

    /// <summary>
    /// Whether spreading the rest evenly over the remaining months takes more than the share of the book value, as the function VDB of spreadsheet programs compares them.
    /// </summary>
    /// <remarks>
    /// The months of the year are a factor of both sides. Without dividing, the comparison is exact.
    /// </remarks>
    private bool TakesMoreWhenSpread(EDecimal bookValue, EDecimal rate, int monthsLeft) =>
        bookValue.Subtract(terms.ResidualValue).Multiply(MONTHS_PER_YEAR).CompareTo(bookValue.Multiply(rate).Multiply(monthsLeft)) > 0;

    /// <summary>
    /// Divides an amount and rounds it once, when the terms say so to their decimal places, where 5 is rounded up.
    /// </summary>
    private EDecimal Divide(EDecimal amount, EDecimal divisor) => terms.Decimals is { } decimals
        ? amount.DivideToExponent(divisor, -decimals, ERounding.HalfUp)
        : amount.Divide(divisor, this.context);
}