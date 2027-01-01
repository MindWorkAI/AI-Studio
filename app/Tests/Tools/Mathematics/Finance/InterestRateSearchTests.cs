using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;
using AIStudio.Tools.Mathematics.Finance;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks that the search finds every interest rate, once, and that it says where it cannot tell.
/// </summary>
[TestFixture]
public sealed class InterestRateSearchTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static InterestRates RatesOf(IReadOnlyList<CashFlow> flows) => new InterestRateSearch(CancellationToken.None).Find(flows);

    private static double ValueOf(InterestRate rate) => rate.Low.Add(rate.High).Divide(EDecimal.FromInt32(2), PrecisionContexts.Of(50)).ToDouble();

    /// <summary>
    /// From https://support.microsoft.com/en-us/excel/functions/irr-function.
    /// </summary>
    [TestCase(new[] { -70_000.0, 12_000, 15_000, 18_000, 21_000 }, -0.021)]
    [TestCase(new[] { -70_000.0, 12_000, 15_000, 18_000, 21_000, 26_000 }, 0.087)]
    [TestCase(new[] { -70_000.0, 12_000, 15_000 }, -0.444)]
    public void TheRateIsTheOneOfTheSpreadsheet(double[] amounts, double expected)
    {
        var found = RatesOf(CashFlows.Of(amounts.Select(amount => (decimal)amount)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Rates.Select(ValueOf), Is.EqualTo(new[] { expected }).Within(0.0005));
            Assert.That(found.Doubts, Is.Empty);
            Assert.That(found.IsComplete, Is.True);
        }
    }

    /// <summary>
    /// From https://support.microsoft.com/en-us/office/xirr-function-de1242ec-6477-445b-b11b-a303ad9adc9d, which says that its method is accurate to 0.000001 percent.
    /// </summary>
    [Test]
    public void TheRateOfDatesIsTheOneOfTheSpreadsheet() => Assert.That(RatesOf(CashFlows.OfExcelDates).Rates.Select(ValueOf), Is.EqualTo(new[] { 0.373362535 }).Within(1e-8));

    /// <summary>
    /// The values follow from the factors, such as -100 * (x - 1.1) * (x - 1.2) for the growth x = 1 + r.
    /// </summary>
    [TestCase(new[] { -100.0, 230, -132 }, "1/10 1/5", TestName = "Two changes of the sign may mean two rates")]
    [TestCase(new[] { -100.0, 200, -132 }, "", TestName = "They may also mean none")]
    [TestCase(new[] { -100.0, 220, -121 }, "1/10", TestName = "The value may touch 0 without crossing it")]
    [TestCase(new[] { -100.0, 220, -120.9999 }, "99/1000 101/1000", TestName = "Two rates close to each other")]
    [TestCase(new[] { -100.0, 100 }, "0", TestName = "Without a gain, the rate is 0")]
    [TestCase(new[] { -100.0, 200, -100 }, "0", TestName = "The value may touch 0 at the rate 0")]
    [TestCase(new[] { -100.0, 210, -110 }, "0 1/10", TestName = "The rate 0 may have company")]
    [TestCase(new[] { -100.0, 50 }, "-1/2", TestName = "A loss has a rate below 0")]
    [TestCase(new[] { -100.0, 0, 0, 800 }, "1", TestName = "Periods without a payment count")]
    public void EveryRateIsFoundOnce(double[] amounts, string expectedRates)
    {
        var found = RatesOf(CashFlows.Of(amounts.Select(amount => (decimal)amount)));
        var expected = expectedRates.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ERational.FromString).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Rates.Select(rate => rate.Exact), Is.EqualTo(expected).Using<ERational?>((first, second) => first is not null && second is not null && first.CompareTo(second) is 0));
            Assert.That(found.Doubts, Is.Empty);
            Assert.That(found.IsComplete, Is.True);
        }
    }

    [TestCase(new[] { 100.0, 50, 20 })]
    [TestCase(new[] { -100.0 })]
    [TestCase(new[] { 0.0, 0 })]
    public void WithoutBothSignsThereIsNoRate(double[] amounts)
    {
        var found = RatesOf(CashFlows.Of(amounts.Select(amount => (decimal)amount)));
        Assert.That(found.Rates.Count + found.Doubts.Count, Is.Zero);
    }

    [Test]
    public void NeitherTheOrderNorTheFirstTimeMatters()
    {
        CashFlow[] flows = [new(132, ERational.Create(14, 2)), new(-90, ERational.FromInt32(5)), new(-10, ERational.Create(10, 2)), new(-230, ERational.FromInt32(6))];

        Assert.That(RatesOf([flows[3] with { Amount = 230 }, flows[0] with { Amount = -132 }, flows[1], flows[2]]).Rates.Select(rate => rate.Exact!.ToDouble()), Is.EqualTo(new[] { 0.1, 0.2 }));
    }

    /// <summary>
    /// The value only touches 0 at 10%, and with a power such as 31/365, no fraction can prove it.
    /// </summary>
    [Test]
    public void WhereNobodyCanTellTheSearchSaysSo()
    {
        var month = ERational.Create(31, 365);
        var payment = 200 * (decimal)Math.Pow(1.1, 31 / 365.0);
        var last = -payment * payment / 400;
        var found = RatesOf([new(-100, ERational.Zero), new(payment, month), new(last, month + month)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Rates, Is.Empty);
            Assert.That(found.Doubts, Has.Count.EqualTo(1));
            Assert.That(found.Doubts[0].HasRate, Is.False);
            Assert.That(found.Doubts[0].Low.ToDouble(), Is.LessThan(0.1).And.GreaterThan(0.09999));
            Assert.That(found.Doubts[0].High.ToDouble(), Is.GreaterThan(0.1).And.LessThan(0.10001));
            Assert.That(found.IsComplete, Is.True);
        }
    }

    [Test]
    public void ThreeTimesTheSameRateLeavesADoubtNextToIt()
    {
        // (1.1 - x)^3:
        var found = RatesOf(CashFlows.Of(-1, 3.3m, -3.63m, 1.331m));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Rates.Single().Exact!.CompareTo(ERational.Create(1, 10)), Is.Zero);
            Assert.That(found.Doubts.Single().HasRate, Is.False, "The rate which it holds for certain is the one already found.");
        }
    }

    /// <summary>
    /// The value has to change its sign within each rate which was found. This computes it in another way, with many digits.
    /// </summary>
    [Test]
    public void TheValueChangesItsSignAtEveryRate([Range(1, 12)] int seed, [Values] bool withDates)
    {
        var random = new Random(seed);
        var start = new DateOnly(2027, 1, 31);
        var flows = Enumerable.Range(0, 5 * seed * seed).Select(index => new CashFlow(
            EDecimal.FromDecimal(random.Next(-100_000, 100_000) / 100m),
            withDates ? DayCountConvention.ACT_ACT.YearsBetween(start, start.AddDays(random.Next(20_000))) : ERational.FromInt32(index))).ToList();

        var found = RatesOf(flows);
        var value = new PresentValue(flows, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.IsComplete, Is.True);
            Assert.That(found.Doubts, Is.Empty);
            foreach (var rate in found.Rates)
            {
                Assert.That(value.At(rate.Low).Sign * value.At(rate.High).Sign, Is.EqualTo(-1));
                Assert.That(MathFormatting.CountMatchingDigits(rate.Low, rate.High, 20), Is.GreaterThanOrEqualTo(8));
            }
        }
    }

    /// <summary>
    /// Every positive root of the polynomial in 1 / (1 + r) is a rate. Another method finds all of its roots and proves that none is missing.
    /// </summary>
    [Test]
    public async Task NoRateIsMissing([Range(1, 20)] int seed)
    {
        var random = new Random(seed);
        var amounts = Enumerable.Range(0, 11).Select(index => index is 0 or 10 ? 1 + random.Next(50) : random.Next(-60, 60)).ToList();
        var polynomial = string.Join(" + ", amounts.Select((amount, power) => $"({amount})*x^{power}"));
        var roots = await SERVICE.ComputeAsync(token =>
        {
            var arithmetic = new ExactArithmetic(Domain.Complex, new(), NullLogger.Instance, token);
            var unknown = arithmetic.Ring.UnknownFor(MathS.Var("x")).Unknowns.Single();
            return new PolynomialRootFinder(arithmetic, token).Find(arithmetic.Reader.Read(EntryReader.Read(polynomial, "polynomial")).Numerator, unknown)!.Numbers;
        });

        var expected = roots.OfType<Entity.Number.Real>().Select(root => root.EDecimal.ToDouble()).Where(root => root > 0).Select(root => 1 / root - 1).Order().ToList();

        Assert.That(RatesOf(CashFlows.Of(amounts.Select(amount => (decimal)amount))).Rates.Select(ValueOf), Is.EqualTo(expected).Within(1e-9).Percent);
    }

    /// <summary>
    /// A model passes on what it computed before, with twenty digits and more. In the first series, a hair is missing to the sum of 0, which a shorter number would lose.
    /// </summary>
    [Test]
    public void AmountsKeepAllOfTheirDigits()
    {
        const string AMOUNT = "1000000000000000.00000000000000000001";
        CashFlow[] almostZero = [new(EDecimal.FromString("-1000000000000000"), ERational.Zero), new(EDecimal.FromString(AMOUNT), ERational.One)];
        CashFlow[] zero = [new(EDecimal.FromString("-" + AMOUNT), ERational.Zero), new(EDecimal.FromString(AMOUNT), ERational.One)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RatesOf(almostZero).Rates.Select(rate => rate.Exact), Does.Not.Contain(ERational.Zero));
            Assert.That(RatesOf(zero).Rates.Single().Exact, Is.EqualTo(ERational.Zero));
        }
    }

    /// <summary>
    /// The longest series the tools take. What a search costs is counted in payments, so that the limit does not depend on the computer.
    /// </summary>
    [TestCase("loan", 100_000)]
    [TestCase("alternating", 400_000)]
    [TestCase("dates", 400_000)]
    public void ALongSeriesTakesFarLessThanTheLimit(string kind, int mostWork)
    {
        var random = new Random(7);
        var flows = kind switch
        {
            "loan" => CashFlows.OfLoan(300_000, 1_432.25m, 1_200),
            "alternating" => CashFlows.Of(Enumerable.Range(0, 1_200).Select(index => (index % 2 is 0 ? -1 : 1) * (decimal)random.Next(50, 150))),
            _ => [..Enumerable.Range(0, 1_200).Select(index => new CashFlow(index is 0 ? -100_000 : random.Next(-200, 400), DayCountConvention.ACT_ACT.YearsBetween(new(2027, 1, 1), new DateOnly(2027, 1, 1).AddDays(index is 0 ? 0 : random.Next(36_500)))))],
        };

        var search = new InterestRateSearch(CancellationToken.None);
        var found = search.Find(flows);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Rates, Is.Not.Empty);
            Assert.That(found.IsComplete, Is.True);
            Assert.That(search.Work, Is.LessThan(mostWork));
        }
    }

    [Test]
    public void ASeriesMadeUpToBeHardStopsAtTheLimit()
    {
        // (x - 1.01) * (x - 1.02) * ... * (x - 1.10):
        var amounts = Enumerable.Range(1, 10).Aggregate(new List<decimal> { 1 }, (factors, root) =>
            [..Enumerable.Range(0, factors.Count + 1).Select(index => (index < factors.Count ? factors[index] : 0) - (index > 0 ? factors[index - 1] * (1 + root / 100m) : 0))]);

        var search = new InterestRateSearch(CancellationToken.None);
        var found = search.Find(CashFlows.Of(amounts));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.IsComplete, Is.False);
            Assert.That(search.Work, Is.LessThan(MathLimits.MAX_RATE_SEARCH_WORK * 1.01));
        }
    }

    [Test]
    public void EvenARateWithoutAnyMeaningIsFound()
    {
        // A thousand times the money after a day:
        var found = RatesOf([new(-100, ERational.Zero), new(100_000, ERational.Create(1, 365))]);

        Assert.That(MathFormatting.FormatDecimal(found.Rates.Single().Low, 5), Is.EqualTo("1e+1095"));
    }

    [Test]
    public void ACancelledSearchStops() => Assert.That(() => new InterestRateSearch(new(canceled: true)).Find(CashFlows.Of(-1, 2)), Throws.InstanceOf<OperationCanceledException>());
}