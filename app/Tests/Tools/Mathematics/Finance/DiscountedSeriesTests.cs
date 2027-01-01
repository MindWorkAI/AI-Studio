using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks that the bounds of the values hold, since everything the search for interest rates says depends on them.
/// </summary>
[TestFixture]
public sealed class DiscountedSeriesTests
{
    /// <summary>
    /// The exponents reach from nearly no interest to one where only the first payment is left.
    /// </summary>
    [Test]
    public void TheValueLiesWithinItsBounds([Values(1, 2, 3)] int seed, [Values(1e-12, 1e-3, 0.05, 1, 40)] double exponent)
    {
        var random = new Random(seed);
        var amounts = Enumerable.Range(0, 1_000).Select(_ => random.Next(-10_000, 10_000) + 0.5m).ToArray();
        var times = Enumerable.Range(0, 1_000).Select(index => index is 0 ? ERational.Zero : ERational.Create(random.Next(1, 36_500), 365)).ToArray();
        var flows = amounts.Select((amount, index) => new CashFlow(EDecimal.FromDecimal(amount), times[index])).ToList();
        var point = DiscountedSeries.Of(flows, fromEnd: false).At(exponent);

        var context = EContext.ForPrecision(60);
        var value = EDecimal.Zero;
        var slope = EDecimal.Zero;
        for (var index = 0; index < amounts.Length; index++)
        {
            var time = times[index].ToEDecimal(context);
            var term = EDecimal.FromDouble(exponent).Multiply(time, context).Negate().Exp(context).Multiply(EDecimal.FromDecimal(amounts[index]), context);
            value = value.Add(term, context);
            slope = slope.Add(term.Multiply(time, context), context);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Contains(point.Value, value), Is.True, $"{value} is not within {point.Value}.");
            Assert.That(Contains(point.SlopeUpTo(point), slope), Is.True, $"{slope} is not within {point.SlopeUpTo(point)}.");
            Assert.That(point.Value.High - point.Value.Low, Is.LessThan(1e-7), "Bounds which are far apart tell nothing.");
        }
    }

    private static bool Contains(Bounds bounds, EDecimal value) => EDecimal.FromDouble(bounds.Low).CompareTo(value) <= 0 && EDecimal.FromDouble(bounds.High).CompareTo(value) >= 0;
}