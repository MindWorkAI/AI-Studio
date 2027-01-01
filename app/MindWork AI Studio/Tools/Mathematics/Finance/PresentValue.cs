using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Computes what a series of payments is worth at an interest rate, with many digits and a bound for the error.
/// </summary>
/// <remarks>
/// The formula book holds this sum as net_present_value. Written out for hundreds of payments, its expression would take
/// seconds, so this computes step by step, and a test proves with symbols that both are the same.
/// </remarks>
/// <param name="flows">The payments in any order, one at least. The values are those at the time 0.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class PresentValue(IReadOnlyList<CashFlow> flows, CancellationToken token)
{
    /// <summary>
    /// How many digits every step carries. Dates cost about eight of them, since a day is a high power of the smallest unit of time.
    /// </summary>
    private const int DIGITS = 60;

    /// <summary>
    /// How many roundings a payment goes through at most, apart from those of its power.
    /// </summary>
    private const int ROUNDINGS_PER_PAYMENT = 10;

    /// <summary>
    /// The value of the series.
    /// </summary>
    /// <param name="rate">The interest rate per unit of the times as a fraction, above -1.</param>
    public CertainNumber At(EDecimal rate)
    {
        var context = PrecisionContexts.Of(DIGITS);
        var growth = rate.Add(EDecimal.One);
        if (growth.Sign <= 0)
            throw new ArgumentOutOfRangeException(nameof(rate), rate.ToString(), "The interest rate has to be above -100%.");

        // The smallest unit of time of which every payment lies a whole number away from the others:
        var payments = flows.OrderBy(flow => flow.Time).ToList();
        var parts = payments.Select(flow => flow.Time.ToLowestTerms().Denominator).Aggregate(EInteger.One, LeastCommonMultiple);
        var positions = payments.Select(flow => (flow.Time * ERational.FromEInteger(parts)).ToEInteger()).ToList();
        var discount = parts.CompareTo(EInteger.One) is 0
            ? EDecimal.One.Divide(growth, context)
            : growth.Log(context).Divide(EDecimal.FromEInteger(parts), context).Negate().Exp(context);

        var factors = new List<EDecimal>(payments.Count);
        var knownFactors = new Dictionary<EInteger, EDecimal>();
        for (var index = 0; index < payments.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var distance = index is 0 ? positions[0] : positions[index] - positions[index - 1];
            if (!knownFactors.TryGetValue(distance, out var factor))
                knownFactors[distance] = factor = PowerOf(discount, distance, context);

            factors.Add(factor);
        }

        var amounts = payments.Select(flow => EDecimal.FromDecimal(flow.Amount)).ToList();
        var value = Discount(amounts, factors, (sum, factor, amount) => sum.MultiplyAndAdd(factor, amount, context)).Multiply(factors[0], context);
        var size = Discount([..amounts.Select(amount => amount.Abs())], factors, (sum, factor, amount) => sum.MultiplyAndAdd(factor, amount, context)).Multiply(factors[0], context);

        // Each rounding is off by less than one unit of the last digit, and the one of the discount factor counts as often as its power says:
        var roundings = positions[^1].Abs() + positions[0].Abs() + EInteger.FromInt32(ROUNDINGS_PER_PAYMENT * payments.Count);
        return new(value, size.Multiply(EDecimal.FromEInteger(roundings), context).ScaleByPowerOfTen(2 - DIGITS));
    }

    /// <summary>
    /// Adds the payments of a series up from the last one to the first, and discounts the sum before each step.
    /// </summary>
    /// <remarks>
    /// It takes any kind of number, so that a test proves with symbols that the sum is the one of the formula book.
    /// </remarks>
    /// <param name="amounts">The payments in the order of their times.</param>
    /// <param name="factors">What an amount at the time of a payment is worth at the time of the one before. The first factor is not used.</param>
    /// <param name="multiplyAndAdd">Multiplies the first number by the second and adds the third.</param>
    /// <typeparam name="T">The kind of number.</typeparam>
    /// <returns>The value at the time of the first payment.</returns>
    internal static T Discount<T>(IReadOnlyList<T> amounts, IReadOnlyList<T> factors, Func<T, T, T, T> multiplyAndAdd)
    {
        var value = amounts[^1];
        for (var index = amounts.Count - 1; index > 0; index--)
            value = multiplyAndAdd(value, factors[index], amounts[index - 1]);

        return value;
    }

    private static EInteger LeastCommonMultiple(EInteger first, EInteger second) => first / first.Gcd(second) * second;

    /// <summary>
    /// A whole power by repeated squaring, whose error grows with the exponent only.
    /// </summary>
    private static EDecimal PowerOf(EDecimal value, EInteger exponent, EContext context)
    {
        var power = EDecimal.One;
        var square = exponent.Sign < 0 ? EDecimal.One.Divide(value, context) : value;
        for (var remaining = exponent.Abs(); !remaining.IsZero; remaining >>= 1)
        {
            if (!remaining.IsEven)
                power = power.Multiply(square, context);

            square = square.Multiply(square, context);
        }

        return power;
    }
}