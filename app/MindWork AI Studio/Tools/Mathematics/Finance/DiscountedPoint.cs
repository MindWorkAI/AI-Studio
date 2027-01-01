namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// What a series of payments is worth at one interest rate, see DiscountedSeries.
/// </summary>
/// <param name="Exponent">The rate as the series counts it, 0 or more.</param>
/// <param name="Received">The value of all payments above 0.</param>
/// <param name="Paid">The size of the value of all payments below 0.</param>
/// <param name="ReceivedSlope">How fast the first value falls when the exponent grows.</param>
/// <param name="PaidSlope">How fast the second value falls when the exponent grows.</param>
/// <param name="Value">The value of the whole series.</param>
internal sealed record DiscountedPoint(double Exponent, Bounds Received, Bounds Paid, Bounds ReceivedSlope, Bounds PaidSlope, Bounds Value)
{
    /// <summary>
    /// What the series is worth anywhere between this point and a later one.
    /// </summary>
    /// <remarks>
    /// Each of the two values only falls, so the values at both ends are its bounds in between.
    /// </remarks>
    public Bounds ValueUpTo(DiscountedPoint end) => Falling(this.Received, end.Received) - Falling(this.Paid, end.Paid);

    /// <summary>
    /// How fast the value of the series falls anywhere between this point and a later one; below 0 where it grows.
    /// </summary>
    public Bounds SlopeUpTo(DiscountedPoint end) => Falling(this.ReceivedSlope, end.ReceivedSlope) - Falling(this.PaidSlope, end.PaidSlope);

    private static Bounds Falling(Bounds start, Bounds end) => new(end.Low, start.High);
}