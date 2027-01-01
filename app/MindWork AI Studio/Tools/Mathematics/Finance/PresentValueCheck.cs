using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Checks what PresentValue computed in another way: with floating-point numbers and the bounds of their errors.
/// </summary>
internal static class PresentValueCheck
{
    /// <summary>
    /// How many digits the step to the exponent of the series carries, far more than a floating-point number has.
    /// </summary>
    private const int DIGITS = 50;

    /// <summary>
    /// Whether the value lies within the bounds.
    /// </summary>
    /// <param name="flows">The payments in any order, one at least.</param>
    /// <param name="rate">The interest rate per unit of the times as a fraction, above -1.</param>
    /// <param name="value">What the payments are worth at the time 0.</param>
    public static bool Confirms(IReadOnlyList<CashFlow> flows, EDecimal rate, EDecimal value)
    {
        var context = PrecisionContexts.Of(DIGITS);
        var logarithm = rate.Add(EDecimal.One).Log(context);
        var isBelowZero = rate.Sign < 0;
        var series = DiscountedSeries.Of(flows, fromEnd: isBelowZero);

        // The floating-point number may lie on either side of the true exponent, and its neighbors enclose both:
        var exponent = logarithm.Abs().ToDouble();
        var start = series.At(Math.Max(0, Math.BitDecrement(exponent)));
        var bounds = start.ValueUpTo(series.At(Math.BitIncrement(exponent)));

        // The series counts from its first or last payment, and the value from the time 0:
        var origin = isBelowZero ? flows.Max(flow => flow.Time)! : flows.Min(flow => flow.Time)!;
        var valueAtOrigin = value.Multiply(logarithm.Multiply(origin.ToEDecimal(context), context).Exp(context), context);
        return EDecimal.FromDouble(bounds.Low).CompareTo(valueAtOrigin) <= 0 && EDecimal.FromDouble(bounds.High).CompareTo(valueAtOrigin) >= 0;
    }
}