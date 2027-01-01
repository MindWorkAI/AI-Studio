using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Tells whether an interest rate which was found with floating-point numbers is a simple fraction, such as 1/10.
/// </summary>
/// <remarks>
/// It takes the simplest fraction within the range and computes the value of the series there without any rounding. Nothing
/// else can show that the series is worth 0 where its value touches 0 without crossing it.
/// </remarks>
internal sealed class ExactInterestRate
{
    /// <summary>
    /// The largest denominator of a rate which is tried. Every number has a fraction close by, but it is hardly ever its value.
    /// </summary>
    private const int MAX_DENOMINATOR = 1_000_000;

    private readonly IReadOnlyList<EInteger> amounts;

    private readonly IReadOnlyList<int> times;

    private ExactInterestRate(IReadOnlyList<EInteger> amounts, IReadOnlyList<int> times)
    {
        this.amounts = amounts;
        this.times = times;
    }

    /// <summary>
    /// Takes a series, when its payments lie whole units of time apart. Any other power of a fraction is no fraction.
    /// </summary>
    /// <param name="flows">The payments, the first one at the time 0.</param>
    /// <returns>The test, or null for other payments.</returns>
    public static ExactInterestRate? For(IReadOnlyList<CashFlow> flows)
    {
        if (flows.Any(flow => !flow.Time.IsInteger()))
            return null;

        var numbers = flows.Select(flow => EDecimal.FromDecimal(flow.Amount)).ToList();
        var decimals = numbers.Max(number => -number.Exponent.ToInt32Checked());
        return new([..numbers.Select(number => number.ScaleByPowerOfTen(Math.Max(decimals, 0)).ToEInteger())], [..flows.Select(flow => flow.Time.ToInt32Checked())]);
    }

    /// <summary>
    /// The simplest fraction of a range, when the series is worth exactly 0 there.
    /// </summary>
    /// <param name="low">Where the range begins, above -1.</param>
    /// <param name="high">Where the range ends.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The rate, or null when it is another number.</returns>
    public ERational? FindIn(EDecimal low, EDecimal high, CancellationToken token)
    {
        var candidate = SimplestBetween(ERational.FromEDecimal(low), ERational.FromEDecimal(high));
        return candidate is not null && this.IsWorthNothingAt(candidate, token) ? candidate : null;
    }

    /// <summary>
    /// Adds the payments up from the first to the last, each as it grew until the last one, times the power of the denominator.
    /// </summary>
    private bool IsWorthNothingAt(ERational rate, CancellationToken token)
    {
        var growth = rate + ERational.One;
        var value = EInteger.Zero;
        var denominators = EInteger.One;
        for (var index = 0; index < this.amounts.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var distance = index is 0 ? 0 : this.times[index] - this.times[index - 1];
            denominators *= growth.Denominator.Pow(distance);
            value = value * growth.Numerator.Pow(distance) + this.amounts[index] * denominators;
        }

        return value.IsZero;
    }

    /// <summary>
    /// The fraction with the smallest denominator of a range, by continued fractions; null when that is above the limit.
    /// </summary>
    private static ERational? SimplestBetween(ERational low, ERational high)
    {
        if (low.Sign <= 0 && high.Sign >= 0)
            return ERational.Zero;

        if (high.Sign < 0)
            return SimplestBetween(-high, -low) is { } opposite ? -opposite : null;

        // The last two fractions which the whole numbers taken off so far stand for:
        var previousNumerator = EInteger.Zero;
        var previousDenominator = EInteger.One;
        var numerator = EInteger.One;
        var denominator = EInteger.Zero;
        while (true)
        {
            var whole = low.Numerator.Divide(low.Denominator);
            var isLast = ERational.FromEInteger(whole).CompareTo(low) is 0;
            if (!isLast && ERational.FromEInteger(whole + EInteger.One).CompareTo(high) <= 0)
            {
                whole += EInteger.One;
                isLast = true;
            }

            var nextNumerator = whole * numerator + previousNumerator;
            var nextDenominator = whole * denominator + previousDenominator;
            if (nextDenominator.CompareTo(MAX_DENOMINATOR) > 0)
                return null;

            if (isLast)
                return ERational.Create(nextNumerator, nextDenominator).ToLowestTerms();

            previousNumerator = numerator;
            previousDenominator = denominator;
            numerator = nextNumerator;
            denominator = nextDenominator;
            var wholePart = ERational.FromEInteger(whole);
            var nextLow = ERational.One / (high - wholePart);
            high = ERational.One / (low - wholePart);
            low = nextLow;
        }
    }
}