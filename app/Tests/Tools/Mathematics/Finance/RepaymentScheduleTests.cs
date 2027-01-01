using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks repayment schedules against published ones, the functions of a spreadsheet program, and the formula book.
/// </summary>
[TestFixture]
public sealed class RepaymentScheduleTests
{
    private const int MONTHS = 12;

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static LoanTerms LoanOf(string amount, string annualRate, int periodsPerYear = MONTHS, RepaymentKind repayment = RepaymentKind.EQUAL_PAYMENTS, PaymentTiming timing = PaymentTiming.END_OF_PERIOD) => new(EDecimal.FromString(amount), EDecimal.FromString(annualRate), periodsPerYear, repayment, timing);

    /// <summary>
    /// Computes a schedule, which has to pass its check as well.
    /// </summary>
    private static async Task<RepaymentPlan> PlanOf(LoanTerms terms)
    {
        var (plan, isConfirmed) = await SERVICE.ComputeAsync(token =>
        {
            var computed = new RepaymentSchedule(terms, token).Compute();
            return KeyValuePair.Create(computed, RepaymentPlanCheck.Confirms(computed, token));
        });

        Assert.That(isConfirmed, Is.True, "The check does not confirm the schedule.");
        return plan;
    }

    private static string Cents(EDecimal amount) => amount.Quantize(-2, ERounding.HalfUp).ToPlainString();

    /// <summary>
    /// The numbers of a payment in the order of the columns: opening balance, payment, interest, principal, and closing balance.
    /// </summary>
    private static string[] Row(RepaymentPlan plan, int number)
    {
        var period = plan.Periods[number - 1];
        return [Cents(period.OpeningBalance), Cents(period.Payment), Cents(period.Interest), Cents(period.Principal), Cents(period.ClosingBalance)];
    }

    /// <summary>
    /// The loan of 300,000 at 4% with an initial repayment of 2% from https://www.finanz.de/finanzierung/tilgung/, whose calculator does not round.
    /// </summary>
    [TestCase(1, "11888.77", "6111.23", "293888.77")]
    [TestCase(5, "10830.31", "7169.69", "266850.51")]
    [TestCase(10, "9245.83", "8754.17", "226375.10")]
    [TestCase(15, "7311.19", "10688.81", "176954.76")]
    [TestCase(20, "4949.00", "13051.00", "116612.69")]
    [TestCase(25, "2064.78", "15935.22", "42935.23")]
    public async Task TheYearsAreThoseOfAPublishedSchedule(int year, string expectedInterest, string expectedPrincipal, string expectedBalance)
    {
        var plan = await PlanOf(LoanOf("300000", "0.04") with { Payment = EDecimal.FromInt32(1_500) });
        var found = plan.SumByYear(number => (number - 1) / MONTHS + 1)[year - 1];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Year, Is.EqualTo(year));
            Assert.That(Cents(found.Interest), Is.EqualTo(expectedInterest));
            Assert.That(Cents(found.Principal), Is.EqualTo(expectedPrincipal));
            Assert.That(Cents(found.Payments), Is.EqualTo("18000.00"));
            Assert.That(Cents(found.ClosingBalance), Is.EqualTo(expectedBalance));
        }
    }

    /// <summary>
    /// The same loan with other initial repayments, from the second table of the page.
    /// </summary>
    [TestCase(1_250, 40 * MONTHS + 4, "304545.04", "263187.55")]
    [TestCase(1_500, 27 * MONTHS + 7, "195199.32", "226375.10")]
    [TestCase(1_750, 21 * MONTHS + 3, "145573.04", "189562.65")]
    [TestCase(2_000, 17 * MONTHS + 5, "116581.76", "152750.20")]
    public async Task TheTermIsThatOfAPublishedSchedule(int payment, int expectedNumber, string expectedInterest, string expectedBalanceAfterTenYears)
    {
        var plan = await PlanOf(LoanOf("300000", "0.04") with { Payment = EDecimal.FromInt32(payment) });
        var fixedInterestPeriod = await PlanOf(LoanOf("300000", "0.04") with { Payment = EDecimal.FromInt32(payment), NumberOfPayments = 10 * MONTHS });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Periods, Has.Count.EqualTo(expectedNumber));
            Assert.That(Cents(plan.TotalInterest), Is.EqualTo(expectedInterest));
            Assert.That(plan.LastPeriod.ClosingBalance.IsZero, Is.True);
            Assert.That(plan.LastPeriod.Payment.CompareTo(EDecimal.FromInt32(payment)), Is.LessThan(0));
            Assert.That(fixedInterestPeriod.Periods, Has.Count.EqualTo(10 * MONTHS));
            Assert.That(Cents(fixedInterestPeriod.LastPeriod.ClosingBalance), Is.EqualTo(expectedBalanceAfterTenYears));
        }
    }

    /// <summary>
    /// From https://support.microsoft.com/en-us/excel/functions/cumipmt-function and .../cumprinc-function: 125,000 at 9% for 30 years.
    /// </summary>
    [Test]
    public async Task TheInterestIsThatOfTheSpreadsheet()
    {
        var plan = await PlanOf(LoanOf("125000", "0.09") with { NumberOfPayments = 30 * MONTHS });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Periods[0].Interest.ToDouble(), Is.EqualTo(937.5).Within(1e-9));
            Assert.That(plan.Periods[0].Principal.ToDouble(), Is.EqualTo(68.27827118).Within(1e-8));
            Assert.That(plan.SumByYear(number => (number - 1) / MONTHS + 1)[1].Interest.ToDouble(), Is.EqualTo(11_135.23213).Within(1e-5));
        }
    }

    /// <summary>
    /// The three schedules of https://de.wikipedia.org/wiki/Tilgungsdarlehen for 100,000 at 5% over five years. The page rounds the annuity to whole
    /// euros, so its cents were computed with the decimal module of Python.
    /// </summary>
    [TestCase(RepaymentKind.EQUAL_PRINCIPAL, "15000.00", new[] { "100000.00", "25000.00", "5000.00", "20000.00", "80000.00" }, new[] { "20000.00", "21000.00", "1000.00", "20000.00", "0.00" })]
    [TestCase(RepaymentKind.EQUAL_PAYMENTS, "15487.41", new[] { "100000.00", "23097.48", "5000.00", "18097.48", "81902.52" }, new[] { "21997.61", "23097.49", "1099.88", "21997.61", "0.00" })]
    [TestCase(RepaymentKind.INTEREST_ONLY, "25000.00", new[] { "100000.00", "5000.00", "5000.00", "0.00", "100000.00" }, new[] { "100000.00", "105000.00", "5000.00", "100000.00", "0.00" })]
    public async Task EachKindOfLoanIsRepaidInItsWay(RepaymentKind repayment, string expectedInterest, string[] expectedFirst, string[] expectedLast)
    {
        var plan = await PlanOf(LoanOf("100000", "0.05", 1, repayment) with { NumberOfPayments = 5, Decimals = 2 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Periods, Has.Count.EqualTo(5));
            Assert.That(Cents(plan.TotalInterest), Is.EqualTo(expectedInterest));
            Assert.That(Row(plan, 1), Is.EqualTo(expectedFirst));
            Assert.That(Row(plan, 5), Is.EqualTo(expectedLast));
        }
    }

    /// <summary>
    /// The monthly schedule of the same page: 100,000 at 5%, of which every payment repays 500. The page adds up interest which is not rounded.
    /// </summary>
    [TestCase(1, "100000.00", "916.67", "416.67")]
    [TestCase(2, "99500.00", "914.58", "414.58")]
    [TestCase(5, "98000.00", "908.33", "408.33")]
    [TestCase(199, "1000.00", "504.17", "4.17")]
    [TestCase(200, "500.00", "502.08", "2.08")]
    public async Task EqualRepaymentsLeaveTheInterestFalling(int number, string expectedBalance, string expectedPayment, string expectedInterest)
    {
        var plan = await PlanOf(LoanOf("100000", "0.05", repayment: RepaymentKind.EQUAL_PRINCIPAL) with { NumberOfPayments = 200, Decimals = 2 });
        var period = plan.Periods[number - 1];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { Cents(period.OpeningBalance), Cents(period.Payment), Cents(period.Interest), Cents(period.Principal) }, Is.EqualTo(new[] { expectedBalance, expectedPayment, expectedInterest, "500.00" }));
            Assert.That(plan.TotalInterest.ToDouble(), Is.EqualTo(41_875).Within(0.5));
            Assert.That(plan.RegularPayment, Is.Null);
        }
    }

    /// <summary>
    /// The values were computed with the decimal module of Python, payment by payment.
    /// </summary>
    [Test]
    public async Task TheLastPaymentTakesWhatRoundingLeaves()
    {
        var plan = await PlanOf(LoanOf("200000", "0.035") with { NumberOfPayments = 300, Decimals = 2 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.RegularPayment?.ToPlainString(), Is.EqualTo("1001.25"));
            Assert.That(plan.Periods, Has.Count.EqualTo(300));
            Assert.That(Row(plan, 1), Is.EqualTo(new[] { "200000.00", "1001.25", "583.33", "417.92", "199582.08" }));
            Assert.That(Row(plan, 2), Is.EqualTo(new[] { "199582.08", "1001.25", "582.11", "419.14", "199162.94" }));
            Assert.That(Row(plan, 3), Is.EqualTo(new[] { "199162.94", "1001.25", "580.89", "420.36", "198742.58" }));
            Assert.That(Row(plan, 300), Is.EqualTo(new[] { "996.93", "999.84", "2.91", "996.93", "0.00" }));
            Assert.That(Cents(plan.TotalInterest), Is.EqualTo("100373.59"));
            Assert.That(Cents(plan.TotalPaid), Is.EqualTo("300373.59"));
        }
    }

    /// <summary>
    /// The schedule is computed payment by payment, so this proves with symbols that its balance is the one of the formula book.
    /// </summary>
    [Test]
    public async Task TheBalanceIsThatOfTheFormulaBook()
    {
        var proofs = await SERVICE.ComputeAsync(_ =>
        {
            Entity balance = MathS.Var(LoanFormulas.LOAN.Symbol);
            Entity rate = MathS.Var(FinancialVariables.RATE.Symbol);
            Entity payment = MathS.Var(FinancialVariables.PAYMENT.Symbol);
            var steps = new LoanPeriods<Entity>((left, right) => left + right, (left, right) => left - right);

            var verdicts = new List<IdentityVerdict>();
            for (var number = 1; number <= 4; number++)
            {
                var period = steps.WithPayment(number, balance, balance * rate, payment, 0);
                var formula = FormulaExpression.Read(LoanFormulas.OUTSTANDING_BALANCE).With(new FormulaValues().Set(LoanFormulas.PAYMENTS_MADE, number)).Right;
                verdicts.Add(new IdentityProver(Domain.Real, acceptsConditions: true, NullLogger.Instance).Prove(period.ClosingBalance, formula).Verdict);
                balance = period.ClosingBalance;
            }

            return verdicts;
        });

        Assert.That(proofs, Has.Count.EqualTo(4).And.All.AnyOf(IdentityVerdict.PROVED, IdentityVerdict.PROVED_UNDER_CONDITIONS));
    }

    /// <summary>
    /// With payments in advance, the first one contains no interest, and the others follow the formula of the book for them.
    /// </summary>
    [Test]
    public async Task PaymentsInAdvanceBeginWithoutInterest()
    {
        var exact = await PlanOf(LoanOf("10000", "0.08", timing: PaymentTiming.BEGINNING_OF_PERIOD) with { NumberOfPayments = 10 });
        var rounded = await PlanOf(LoanOf("10000", "0.08", timing: PaymentTiming.BEGINNING_OF_PERIOD) with { NumberOfPayments = 10, Decimals = 2 });

        using (Assert.EnterMultipleScope())
        {
            // The payment is the one of https://support.microsoft.com/en-us/office/pmt-function-0214da64-9a63-4996-bc20-214433fa6441:
            Assert.That(rounded.RegularPayment?.ToPlainString(), Is.EqualTo("1030.16"));
            Assert.That(Row(rounded, 1), Is.EqualTo(new[] { "10000.00", "1030.16", "0.00", "1030.16", "8969.84" }));
            Assert.That(Row(rounded, 2), Is.EqualTo(new[] { "8969.84", "1030.16", "59.80", "970.36", "7999.48" }));
            Assert.That(rounded.Periods, Has.Count.EqualTo(10));
            Assert.That(exact.LastPeriod.Payment.Subtract(exact.RegularPayment).Abs().CompareTo(EDecimal.FromString("1E-30")), Is.LessThan(0), "Without rounding, the last payment is like all others.");
        }
    }

    [Test]
    public async Task ExtraPaymentsShortenTheTerm()
    {
        var terms = LoanOf("200000", "0.035") with { NumberOfPayments = 300, Decimals = 2 };
        var regular = await PlanOf(terms);
        var plan = await PlanOf(terms with { ExtraPayments = new Dictionary<int, EDecimal> { [12] = EDecimal.FromInt32(10_000), [24] = EDecimal.FromInt32(10_000), [290] = EDecimal.FromInt32(10_000) } });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.RegularPayment, Is.EqualTo(regular.RegularPayment));
            Assert.That(Cents(plan.Periods[11].ExtraPayment), Is.EqualTo("10000.00"));
            Assert.That(plan.Periods[11].ClosingBalance, Is.EqualTo(regular.Periods[11].ClosingBalance.Subtract(EDecimal.FromInt32(10_000))));
            Assert.That(plan.Periods, Has.Count.LessThan(290));
            Assert.That(Cents(plan.TotalExtraPayments), Is.EqualTo("20000.00"), "The last one comes after the loan was paid off.");
            Assert.That(plan.TotalInterest.CompareTo(regular.TotalInterest), Is.LessThan(0));
        }
    }

    [Test]
    public async Task AnExtraPaymentIsNotHigherThanTheBalance()
    {
        var plan = await PlanOf(LoanOf("1000", "0.12") with { NumberOfPayments = 12, Decimals = 2, ExtraPayments = new Dictionary<int, EDecimal> { [2] = EDecimal.FromInt32(5_000) } });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Periods, Has.Count.EqualTo(2));
            Assert.That(plan.LastPeriod.ClosingBalance.IsZero, Is.True);
            Assert.That(plan.LastPeriod.ExtraPayment, Is.EqualTo(plan.LastPeriod.OpeningBalance.Subtract(plan.LastPeriod.Principal)));
        }
    }

    [TestCase(RepaymentKind.EQUAL_PAYMENTS)]
    [TestCase(RepaymentKind.EQUAL_PRINCIPAL)]
    public async Task WithoutInterestTheLoanIsDividedIntoItsPayments(RepaymentKind repayment)
    {
        var plan = await PlanOf(LoanOf("1000", "0", repayment: repayment) with { NumberOfPayments = 3, Decimals = 2 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Periods.Select(period => Cents(period.Payment)), Is.EqualTo(new[] { "333.33", "333.33", "333.34" }));
            Assert.That(plan.TotalInterest.IsZero, Is.True);
        }
    }

    [Test]
    public async Task ALoanMayHaveANegativeRate()
    {
        var plan = await PlanOf(LoanOf("1000", "-0.012") with { NumberOfPayments = 12, Decimals = 2 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Cents(plan.Periods[0].Interest), Is.EqualTo("-1.00"));
            Assert.That(plan.TotalInterest.Sign, Is.EqualTo(-1));
            Assert.That(plan.Periods, Has.Count.EqualTo(12));
        }
    }

    /// <summary>
    /// A payment which was computed before has some fifteen digits, and the loan is nevertheless paid off with the last one.
    /// </summary>
    [Test]
    public async Task ATinyRestIsNoPaymentOfItsOwn()
    {
        var plan = await PlanOf(LoanOf("200000", "0.035") with { Payment = EDecimal.FromString("1001.24715147") });

        Assert.That(plan.Periods, Has.Count.EqualTo(300));
    }

    [TestCase("200000", "0.035", "583.33", null, "The payment of 583.33 is not higher than the interest of 583.333333333333 due with payment 1, so it never pays the loan off.")]
    [TestCase("200000", "0.035", "500", 120, "The payment of 500 is not higher than the interest of 583.333333333333 due with payment 1, so it never pays the loan off.")]
    [TestCase("200000", "0.035", "583.34", null, "The payment of 583.34 has not paid off the loan after 1200 payments, and the tool computes no more.")]
    [TestCase("1200", "0.1", "10", null, "The payment of 10 is not higher than the interest of 10 due with payment 1, so it never pays the loan off.")]
    public void APaymentWhichDoesNotRepayTheLoanIsRefused(string amount, string annualRate, string payment, int? number, string expected) =>
        Assert.That(async () => await PlanOf(LoanOf(amount, annualRate) with { Payment = EDecimal.FromString(payment), NumberOfPayments = number }), Throws.InstanceOf<MathComputationException>().With.Message.EqualTo(expected));

    /// <summary>
    /// With equal payments as high as the interest, nothing is repaid until a fixed interest period ends, which some loans agree on.
    /// </summary>
    [Test]
    public async Task APaymentAsHighAsTheInterestKeepsTheBalance()
    {
        var plan = await PlanOf(LoanOf("1200", "0.1") with { Payment = EDecimal.FromInt32(10), NumberOfPayments = 24 });

        Assert.That(plan.LastPeriod.ClosingBalance.CompareTo(EDecimal.FromInt32(1_200)), Is.Zero);
    }

    /// <summary>
    /// Rounded to cents, this payment is the interest of the first month, while the exact one is higher by a tiny fraction of a cent.
    /// </summary>
    [Test]
    public void APaymentWhichRoundingMakesTooLowIsRefused() =>
        Assert.That(async () => await PlanOf(LoanOf("1000000", "1") with { NumberOfPayments = 1_200, Decimals = 2 }), Throws.InstanceOf<MathComputationException>().With.Message.StartsWith("The payment of 83333.33, rounded to 2 decimal places, is not higher than the interest of 83333.33 due with payment 1"));

    /// <summary>
    /// The longest loans at the highest rate, where every rounding grows by hundreds of digits, and at a tiny one, where the formula loses digits.
    /// </summary>
    [TestCase("1", 1)]
    [TestCase("0.98765432109876543210987654321", 1)]
    [TestCase("1", MONTHS)]
    [TestCase("0.035", MONTHS)]
    [TestCase("1E-28", MONTHS)]
    [TestCase("1E-49", MONTHS)]
    [TestCase("1E-3000", MONTHS)]
    [CancelAfter(10_000)]
    public async Task TheLongestLoanEndsWithItsLastPayment(string annualRate, int periodsPerYear)
    {
        var plan = await PlanOf(LoanOf("999999999999999", annualRate, periodsPerYear) with { NumberOfPayments = MathLimits.MAX_PAYMENTS });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Periods, Has.Count.EqualTo(MathLimits.MAX_PAYMENTS));
            Assert.That(MathFormatting.CountMatchingDigits(plan.LastPeriod.Payment, plan.RegularPayment!, 20), Is.EqualTo(20));
        }
    }

    /// <summary>
    /// The check has to notice a schedule with a wrong cent in one of its payments, and one whose interest was computed with another rate.
    /// </summary>
    [Test]
    public async Task TheCheckRefusesAWrongSchedule()
    {
        var plan = await PlanOf(LoanOf("200000", "0.035") with { NumberOfPayments = 300, Decimals = 2 });
        var first = plan.Periods[0];
        var wrongPayment = plan with { Periods = [first with { Payment = first.Payment.Add(EDecimal.FromInt32(2)) }, ..plan.Periods.Skip(1)] };
        var wrongCent = plan with { Periods = [first with { Payment = first.Payment.Add(EDecimal.FromString("0.01")) }, ..plan.Periods.Skip(1)] };
        var wrongRate = plan with { Terms = plan.Terms with { AnnualRate = EDecimal.FromString("0.0351") } };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RepaymentPlanCheck.Confirms(plan, CancellationToken.None), Is.True);
            Assert.That(RepaymentPlanCheck.Confirms(wrongPayment, CancellationToken.None), Is.False);
            Assert.That(RepaymentPlanCheck.Confirms(wrongCent, CancellationToken.None), Is.False);
            Assert.That(RepaymentPlanCheck.Confirms(wrongRate, CancellationToken.None), Is.False);
        }
    }
}