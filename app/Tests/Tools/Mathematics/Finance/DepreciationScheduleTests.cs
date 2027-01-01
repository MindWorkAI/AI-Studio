using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks depreciation schedules against the functions of a spreadsheet program and the formula book.
/// </summary>
[TestFixture]
public sealed class DepreciationScheduleTests
{
    private const int MONTHS = DepreciationSchedule.MONTHS_PER_YEAR;

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static DepreciationTerms AssetOf(string cost, string residualValue, int usefulLifeInYears, DepreciationMethod method, string? rate = null) => new(EDecimal.FromString(cost), EDecimal.FromString(residualValue), method)
    {
        UsefulLifeInMonths = usefulLifeInYears * MONTHS,
        Rate = rate is null ? null : EDecimal.FromString(rate),
    };

    /// <summary>
    /// Computes a schedule, which has to pass its check as well.
    /// </summary>
    private static async Task<DepreciationPlan> PlanOf(DepreciationTerms terms)
    {
        var (plan, isConfirmed) = await SERVICE.ComputeAsync(_ =>
        {
            var computed = new DepreciationSchedule(terms).Compute();
            return KeyValuePair.Create(computed, DepreciationPlanCheck.Confirms(computed));
        });

        Assert.That(isConfirmed, Is.True, "The check does not confirm the schedule.");
        return plan;
    }

    private static string Cents(EDecimal amount) => amount.Quantize(-2, ERounding.HalfUp).ToPlainString();

    private static IEnumerable<string> AmountsOf(DepreciationPlan plan) => plan.Years.Select(year => Cents(year.Amount));

    /// <summary>
    /// The example of the function SLN, https://support.microsoft.com/en-us/office/sln-function-cdb666e5-c1c6-40a7-806a-e695edc2f1c8.
    /// </summary>
    [Test]
    public async Task EvenYearsAreThoseOfASpreadsheet()
    {
        var plan = await PlanOf(AssetOf("30000", "7500", 10, DepreciationMethod.STRAIGHT_LINE));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AmountsOf(plan), Is.EqualTo(Enumerable.Repeat("2250.00", 10)));
            Assert.That(plan.ClosingValue.CompareTo(7_500), Is.Zero);
            Assert.That(plan.Rate, Is.Null);
        }
    }

    /// <summary>
    /// The example of the function DB, https://support.microsoft.com/en-us/office/db-function-354e7d28-5f93-4ff1-8a52-eb4ee549d9d7. It rounds the rate to three decimal places and nothing else.
    /// </summary>
    [Test]
    public async Task ADecliningBalanceIsThatOfASpreadsheet()
    {
        var plan = await PlanOf(AssetOf("1000000", "100000", 6, DepreciationMethod.DECLINING_BALANCE, "0.319") with { MonthsInFirstYear = 7 });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AmountsOf(plan), Is.EqualTo(new[] { "186083.33", "259639.42", "176814.44", "120410.64", "81999.64", "55841.76", "15845.10" }));
            Assert.That(plan.Years.Select(year => year.Months), Is.EqualTo(new[] { 7, 12, 12, 12, 12, 12, 5 }));
        }
    }

    /// <summary>
    /// The examples of the function DDB, https://support.microsoft.com/en-us/office/ddb-function-519a7a37-8772-4c96-85c0-ed2c209717a5, whose rate is a factor divided by the useful life.
    /// </summary>
    [TestCase("0.2", 1, "480.00")]
    [TestCase("0.15", 2, "306.00")]
    [TestCase("0.2", 10, "22.12")]
    public async Task ADoubleDecliningBalanceIsThatOfASpreadsheet(string rate, int year, string expected)
    {
        var plan = await PlanOf(AssetOf("2400", "300", 10, DepreciationMethod.DECLINING_BALANCE, rate));

        Assert.That(Cents(plan.Years[year - 1].Amount), Is.EqualTo(expected));
    }

    /// <summary>
    /// The examples of the function VDB, https://support.microsoft.com/en-us/office/vdb-function-dde4e207-f3fa-488d-91d2-66d55e861d73, which changes to even years as soon as they take more.
    /// </summary>
    /// <remarks>
    /// Its periods are months there, 120 of them, and years here.
    /// </remarks>
    [TestCase(2, 1, 120, "2100.00")]
    [TestCase(2, 7, 18, "396.31")]
    [TestCase(1.5, 7, 18, "311.81")]
    public async Task TheChangeToEvenYearsIsThatOfASpreadsheet(double factor, int firstPeriod, int lastPeriod, string expected)
    {
        var rate = EDecimal.FromDouble(factor).Divide(EDecimal.FromInt32(120), PrecisionContexts.Of(50));
        var plan = await PlanOf(AssetOf("2400", "300", 120, DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE) with { Rate = rate });
        var amount = plan.Years.Where(year => year.Number >= firstPeriod && year.Number <= lastPeriod).Aggregate(EDecimal.Zero, (sum, year) => sum.Add(year.Amount));

        Assert.That(Cents(amount), Is.EqualTo(expected));
    }

    /// <summary>
    /// 30% of 10,000, then 30% of 7,000, and from the year on in which the rest spread over the remaining years takes more, the same amount every year.
    /// </summary>
    [Test]
    public async Task EvenYearsBeginAsSoonAsTheyTakeMore()
    {
        var plan = await PlanOf(AssetOf("10000", "0", 5, DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE, "0.3") with { Decimals = 2 });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AmountsOf(plan), Is.EqualTo(new[] { "3000.00", "2100.00", "1633.33", "1633.33", "1633.34" }));
            Assert.That(plan.Years.Select(year => year.IsStraightLine), Is.EqualTo(new[] { false, false, true, true, true }));
            Assert.That(plan.ClosingValue.IsZero, Is.True);
        }
    }

    [Test]
    public async Task ARateFromTheResidualValueLeadsThere()
    {
        var plan = await PlanOf(AssetOf("10000", "2401", 4, DepreciationMethod.DECLINING_BALANCE) with { Decimals = 2 });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Cents(plan.Rate!), Is.EqualTo("0.30"), "1 - (0.2401)^(1/4) is 0.3.");
            Assert.That(AmountsOf(plan), Is.EqualTo(new[] { "3000.00", "2100.00", "1470.00", "1029.00" }));
            Assert.That(plan.ClosingValue.CompareTo(2_401), Is.Zero);
        }
    }

    /// <summary>
    /// The rounded amounts of the years before differ from the exact ones, so the last year takes what is left.
    /// </summary>
    [Test]
    public async Task TheLastYearMakesUpForTheRounding()
    {
        var declining = await PlanOf(AssetOf("1000", "100", 7, DepreciationMethod.DECLINING_BALANCE) with { Decimals = 0 });
        var even = await PlanOf(AssetOf("1000", "0", 7, DepreciationMethod.STRAIGHT_LINE) with { Decimals = 2 });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(declining.ClosingValue.CompareTo(100), Is.Zero);
            Assert.That(AmountsOf(even), Is.EqualTo(new[] { "142.86", "142.86", "142.86", "142.86", "142.86", "142.86", "142.84" }));
        }
    }

    /// <summary>
    /// A building of 300,000, which loses 3% each year for 33 years and 4 months, and was bought in October.
    /// </summary>
    [Test]
    public async Task AUsefulLifeMayEndWithinAYear()
    {
        var plan = await PlanOf(new(EDecimal.FromInt32(300_000), EDecimal.Zero, DepreciationMethod.STRAIGHT_LINE) { UsefulLifeInMonths = 400, MonthsInFirstYear = 3, Decimals = 2 });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Years, Has.Count.EqualTo(35));
            Assert.That(Cents(plan.Years[0].Amount), Is.EqualTo("2250.00"));
            Assert.That(Cents(plan.Years[1].Amount), Is.EqualTo("9000.00"));
            Assert.That(plan.Years[^1].Months, Is.EqualTo(1));
            Assert.That(Cents(plan.Years[^1].Amount), Is.EqualTo("750.00"));
        }
    }

    [Test]
    public async Task AUsefulLifeMayBeShorterThanAYear()
    {
        var plan = await PlanOf(new(EDecimal.FromInt32(1_200), EDecimal.Zero, DepreciationMethod.STRAIGHT_LINE) { UsefulLifeInMonths = 6, MonthsInFirstYear = 4 });

        Assert.That(AmountsOf(plan), Is.EqualTo(new[] { "800.00", "400.00" }));
    }

    [Test]
    public async Task TheUseOfEachYearDeterminesWhatItTakes()
    {
        var terms = new DepreciationTerms(EDecimal.FromInt32(50_000), EDecimal.FromInt32(5_000), DepreciationMethod.UNITS_OF_PRODUCTION) { TotalOutput = EDecimal.FromInt32(200_000), Decimals = 2 };
        var partOfTheLife = await PlanOf(terms with { Outputs = [EDecimal.FromInt32(30_000), EDecimal.Zero, EDecimal.FromInt32(45_001)] });
        var wholeLife = await PlanOf(terms with { Outputs = [EDecimal.FromInt32(150_000), EDecimal.FromInt32(60_000), EDecimal.FromInt32(1)] });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AmountsOf(partOfTheLife), Is.EqualTo(new[] { "6750.00", "0.00", "10125.23" }), "45,000 times 30,000, 0, and 45,001 of 200,000");
            Assert.That(AmountsOf(wholeLife), Is.EqualTo(new[] { "33750.00", "11250.00", "0.00" }), "More use than planned takes nothing beyond the residual value.");
            Assert.That(wholeLife.ClosingValue.CompareTo(5_000), Is.Zero);
        }
    }

    /// <summary>
    /// Every kind of schedule passes its check, also with amounts which cannot be written out, and with a year which is shorter.
    /// </summary>
    [Test]
    public async Task EveryScheduleIsConfirmed([Values] DepreciationMethod method, [Values(1, 5, 12)] int monthsInFirstYear, [Values(1, 30, 400, 1_200)] int usefulLifeInMonths, [Values(null, 0, 2)] int? decimals)
    {
        var plan = await PlanOf(new(EDecimal.FromString("98765.43"), EDecimal.FromInt32(1_234), method)
        {
            UsefulLifeInMonths = usefulLifeInMonths,
            MonthsInFirstYear = monthsInFirstYear,
            Rate = method is DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE ? EDecimal.FromString("0.07") : null,
            Outputs = [..Enumerable.Range(1, 10).Select(EDecimal.FromInt32)],
            TotalOutput = EDecimal.FromInt32(55),
            Decimals = decimals,
        });

        if (method is not DepreciationMethod.DECLINING_BALANCE)
            Assert.That(Cents(plan.ClosingValue), Is.EqualTo("1234.00"));
    }

    [Test]
    public async Task AWrongScheduleIsNotConfirmed()
    {
        var plan = await PlanOf(AssetOf("10000", "0", 5, DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE, "0.3") with { Decimals = 2 });
        var tenCents = EDecimal.FromString("0.10");
        var movedAmount = plan with { Years = [plan.Years[0] with { Amount = plan.Years[0].Amount.Add(tenCents), ClosingValue = plan.Years[0].ClosingValue.Subtract(tenCents) }, plan.Years[1] with { Amount = plan.Years[1].Amount.Subtract(tenCents) }, ..plan.Years.Skip(2)] };
        var lateChange = await PlanOf(AssetOf("10000", "0", 5, DepreciationMethod.DECLINING_BALANCE, "0.3") with { Decimals = 2 });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(DepreciationPlanCheck.Confirms(movedAmount), Is.False);
            Assert.That(DepreciationPlanCheck.Confirms(plan with { Years = [..plan.Years.Take(4)] }), Is.True, "Every year before the end is right.");
            Assert.That(DepreciationPlanCheck.Confirms(lateChange with { Terms = plan.Terms }), Is.False, "The even years never began.");
        }
    }

    /// <summary>
    /// The steps of the schedule lead to the formulas of the book, for any asset.
    /// </summary>
    [Test]
    public async Task TheStepsLeadToTheFormulasOfTheBook()
    {
        const int YEARS = 4;
        var verdicts = await SERVICE.ComputeAsync(_ =>
        {
            Entity cost = MathS.Var(DepreciationFormulas.COST.Symbol);
            Entity residualValue = MathS.Var(DepreciationFormulas.RESIDUAL_VALUE.Symbol);
            Entity usefulLife = MathS.Var(DepreciationFormulas.USEFUL_LIFE.Symbol);
            Entity rate = MathS.Var(DepreciationFormulas.DEPRECIATION_RATE.Symbol);
            var steps = new DepreciationSteps<Entity>((left, right) => left - right, (left, right) => left * right, (left, right) => left / right);
            var prover = new IdentityProver(Domain.Real, acceptsConditions: true, NullLogger.Instance);

            var found = new List<IdentityVerdict>
            {
                prover.Prove(steps.EvenShare(cost, residualValue, MONTHS, usefulLife * MONTHS), FormulaExpression.Read(DepreciationFormulas.STRAIGHT_LINE).Right).Verdict,
                prover.Prove(steps.EvenShare(cost, residualValue, MathS.Var(DepreciationFormulas.OUTPUT_OF_THE_YEAR.Symbol), MathS.Var(DepreciationFormulas.TOTAL_OUTPUT.Symbol)), FormulaExpression.Read(DepreciationFormulas.UNITS_OF_PRODUCTION).Right).Verdict,
            };

            var bookValue = cost;
            for (var year = 1; year <= YEARS; year++)
            {
                bookValue -= steps.ShareOfBookValue(bookValue, rate, MONTHS, MONTHS);
                var formula = FormulaExpression.Read(DepreciationFormulas.DECLINING_BALANCE).With(new FormulaValues().Set(DepreciationFormulas.YEARS, year)).Right;
                found.Add(prover.Prove(bookValue, formula).Verdict);
            }

            return found;
        });

        Assert.That(verdicts, Is.EqualTo(Enumerable.Repeat(IdentityVerdict.PROVED, YEARS + 2)));
    }
}