using System.Globalization;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks what a series of payments is worth, against the examples of a spreadsheet program and against the formula book.
/// </summary>
[TestFixture]
public sealed class PresentValueTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static CertainNumber ValueOf(IReadOnlyList<CashFlow> flows, string rate) => new PresentValue(flows, CancellationToken.None).At(EDecimal.FromString(rate));

    /// <summary>
    /// From https://support.microsoft.com/en-us/excel/functions/npv-function. That function discounts its first value by one period.
    /// </summary>
    [TestCase("0.1", 1, new[] { -10_000.0, 3_000, 4_200, 6_800 }, 1_188.44)]
    [TestCase("0.08", 0, new[] { -40_000.0, 8_000, 9_200, 10_000, 12_000, 14_500 }, 1_922.06)]
    [TestCase("0.08", 0, new[] { -40_000.0, 8_000, 9_200, 10_000, 12_000, 14_500, -9_000 }, -3_749.47)]
    public void ThePeriodsAreThoseOfTheSpreadsheet(string rate, int firstTime, double[] amounts, double expected)
    {
        var flows = amounts.Select((amount, index) => new CashFlow(EDecimal.FromDecimal((decimal)amount), ERational.FromInt32(firstTime + index))).ToList();

        Assert.That(ValueOf(flows, rate).Value.ToDouble(), Is.EqualTo(expected).Within(0.005));
    }

    /// <summary>
    /// From https://support.microsoft.com/en-us/excel/functions/xnpv-function.
    /// </summary>
    [Test]
    public void TheDatesAreThoseOfTheSpreadsheet() => Assert.That(ValueOf(CashFlows.OfExcelDates, "0.09").Value.ToDouble(), Is.EqualTo(2_086.65).Within(0.005));

    /// <summary>
    /// The sum is computed step by step, so this proves with symbols that it is the one which the formula book shows.
    /// </summary>
    [Test]
    public async Task TheSumIsTheOneOfTheFormulaBook()
    {
        var proof = await SERVICE.ComputeAsync(_ =>
        {
            var rate = MathS.Var(InvestmentFormulas.DISCOUNT_RATE.Symbol);
            List<Entity> amounts = [..Enumerable.Range(0, 5).Select(Entity (index) => MathS.Var($"CF_{index}"))];
            var discounted = PresentValue.Discount(amounts, [..amounts.Select(Entity (_) => 1 / (1 + rate))], (sum, factor, amount) => sum * factor + amount);
            var formula = FormulaExpression.Read(InvestmentFormulas.NET_PRESENT_VALUE).With(new FormulaValues().SetList(FinancialVariables.CASH_FLOW, amounts)).Right;

            // The first payment is not discounted. The prover leaves (1 + r)^0 alone, since 0^0 has no value, but the formula only holds for a rate above -1:
            return new IdentityProver(Domain.Real, acceptsConditions: false, NullLogger.Instance).Prove(discounted, formula.Substitute(MathS.Pow(1 + rate, 0), 1));
        });

        Assert.That(proof, Is.EqualTo(IdentityProof.PROVED));
    }

    /// <summary>
    /// 1,200 payments with the largest powers which dates lead to, compared with a sum of separate powers.
    /// </summary>
    [TestCase("0.0831")]
    [TestCase("-0.27")]
    [TestCase("12.5")]
    public void TheErrorIsNotLargerThanItSays(string rateText)
    {
        var random = new Random(5);
        var start = new DateOnly(2027, 1, 1);
        var flows = Enumerable.Range(0, 1_200).Select(_ => new CashFlow(EDecimal.FromDecimal(random.Next(-100_000, 100_000) / 100m), DayCountConvention.ACT_ACT.YearsBetween(start, start.AddDays(random.Next(36_500))))).ToList();
        var context = EContext.ForPrecision(100);
        var logarithm = EDecimal.FromString(rateText).Add(EDecimal.One).Log(context);
        var expected = flows.Aggregate(EDecimal.Zero, (sum, flow) => sum.Add(flow.Amount.Multiply(logarithm.Multiply(flow.Time.ToEDecimal(context), context).Negate().Exp(context), context), context));

        var found = ValueOf(flows, rateText);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Value.Subtract(expected, context).Abs().CompareTo(found.Error), Is.LessThanOrEqualTo(0), string.Create(CultureInfo.InvariantCulture, $"{found.Value} instead of {expected}"));
            Assert.That(found.CountDigits(30), Is.EqualTo(30));
        }
    }

    /// <summary>
    /// The check computes with floating-point numbers, so it has to agree with the right value and to notice an error in the twelfth digit.
    /// </summary>
    [Test]
    public void TheCheckTellsTheRightValueFromAWrongOne([Values("0.0831", "-0.27", "0", "0.9")] string rateText, [Values(0, 3)] int firstYear)
    {
        var random = new Random(11);
        var flows = Enumerable.Range(0, 1_200).Select(index => new CashFlow(EDecimal.FromDecimal(random.Next(1, 100_000) / 100m), ERational.Create(365 * firstYear + index * 30, 365))).ToList();
        var rate = EDecimal.FromString(rateText);
        var value = ValueOf(flows, rateText).Value;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PresentValueCheck.Confirms(flows, rate, value), Is.True);
            Assert.That(PresentValueCheck.Confirms(flows, rate, value.Multiply(EDecimal.FromString("1.00000000001"))), Is.False);
            Assert.That(PresentValueCheck.Confirms(flows, rate, value.Multiply(EDecimal.FromString("0.99999999999"))), Is.False);
        }
    }

    [Test]
    public void ATimeBeforeTheFirstPaymentDiscountsItAsWell()
    {
        var value = ValueOf([new(121, ERational.FromInt32(2))], "0.1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(value.Value.Subtract(EDecimal.FromInt32(100)).Abs().CompareTo(value.Error), Is.LessThanOrEqualTo(0));
            Assert.That(value.Sign, Is.EqualTo(1));
        }
    }

    [TestCase("-1")]
    [TestCase("-1.5")]
    public void WithoutAnyMoneyLeftThereIsNoValue(string rate) => Assert.That(() => ValueOf(CashFlows.Of(1, 2), rate), Throws.InstanceOf<ArgumentOutOfRangeException>());

    [TestCase("5", "0.1", 1, 1)]
    [TestCase("-5", "0.1", -1, 1)]
    [TestCase("0.05", "0.1", 0, 0)]
    [TestCase("0", "0", 0, 0)]
    public void ANumberHasASignOnlyWhenItsErrorAllowsIt(string value, string error, int expectedSign, int expectedDigits)
    {
        var number = new CertainNumber(EDecimal.FromString(value), EDecimal.FromString(error));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(number.Sign, Is.EqualTo(expectedSign));
            Assert.That(number.CountDigits(15), Is.EqualTo(expectedDigits));
        }
    }
}