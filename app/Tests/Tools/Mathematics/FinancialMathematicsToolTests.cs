using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the results of financial_mathematics against published examples, and what it refuses.
/// </summary>
[TestFixture]
public sealed class FinancialMathematicsToolTests
{
    private static readonly FinancialMathematicsTool TOOL = new(new MathComputationService(NullLogger<MathComputationService>.Instance));

    /// <remarks>
    /// The examples of https://support.microsoft.com/en-us/excel/functions/npv-function. The function NPV discounts its first
    /// value as well, so its first example starts with a period without a cash flow here.
    /// </remarks>
    [TestCase("[0, -10000, 3000, 4200, 6800]", "0.1", "1188.44")]
    [TestCase("[-40000, 8000, 9200, 10000, 12000, 14500]", "0.08", "1922.06")]
    [TestCase("[-40000, 8000, 9200, 10000, 12000, 14500, -9000]", "0.08", "-3749.47")]
    public async Task TheNetPresentValueIsThatOfTheReference(string cashFlows, string rate, string expected)
    {
        var result = await RunAsync($$"""{"operation":"net_present_value","cash_flows":{{cashFlows}},"discount_rate":"{{rate}}"}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rounded(result, "net_present_value", 2), Is.EqualTo(expected));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("net_present_value"));
        }
    }

    /// <remarks>
    /// The example of https://support.microsoft.com/en-us/excel/functions/xnpv-function.
    /// </remarks>
    [Test]
    public async Task TheNetPresentValueOfDatesIsThatOfTheReference()
    {
        var result = await RunAsync("""{"operation":"net_present_value","cash_flows":[-10000,2750,4250,3250,2750],"dates":["2008-01-01","2008-03-01","2008-10-30","2009-02-15","2009-04-01"],"day_count":"act/365","discount_rate":0.09}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rounded(result, "net_present_value", 2), Is.EqualTo("2086.65"));
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "number_of_cash_flows", "sum_of_cash_flows", "first_date", "last_date", "day_count", "discount_rate", "net_present_value", "digits", "formula", "assumptions", "verification" }));
            Assert.That(Text(result, "first_date"), Is.EqualTo("2008-01-01"));
            Assert.That(Text(result, "last_date"), Is.EqualTo("2009-04-01"));
            Assert.That(Text(result, "day_count"), Is.EqualTo("act/365"));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("net_present_value_of_dates"));
            Assert.That(Texts(result, "assumptions"), Is.EqualTo(new[] { "Every cash flow is discounted to the date of the first one, 2008-01-01.", "The discount rate is an effective rate per year." }));
        }
    }

    [Test]
    public async Task AFormulaForTheRateKeepsAllDigits()
    {
        var yearly = await RunAsync("""{"operation":"net_present_value","cash_flows":[-1000,0,0,0,0,0,0,0,0,0,0,0,1060],"discount_rate":"1.06^(1/12) - 1"}""");
        var rounded = await RunAsync("""{"operation":"net_present_value","cash_flows":[-1000,0,0,0,0,0,0,0,0,0,0,0,1060],"discount_rate":"0.004868"}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Math.Abs(Number(yearly, "net_present_value")), Is.LessThan(1e-20m), "Twelve months at this rate are exactly 6%.");
            Assert.That(Text(yearly, "discount_rate"), Is.EqualTo("0.00486755056534304"));
            Assert.That(Rounded(rounded, "net_present_value", 2), Is.EqualTo("-0.01"));
        }
    }

    /// <remarks>
    /// The examples of https://support.microsoft.com/en-us/excel/functions/irr-function.
    /// </remarks>
    [TestCase("[-70000, 12000, 15000, 18000, 21000]", "-2.1")]
    [TestCase("[-70000, 12000, 15000, 18000, 21000, 26000]", "8.7")]
    [TestCase("[-70000, 12000, 15000]", "-44.4")]
    public async Task TheInternalRateOfReturnIsThatOfTheReference(string cashFlows, string expectedPercent)
    {
        var result = await RunAsync($$"""{"operation":"internal_rate_of_return","cash_flows":{{cashFlows}}}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rounded(result["rates"]!.AsArray().Single()!.AsObject(), "rate_percent", 1), Is.EqualTo(expectedPercent));
            Assert.That(result["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    /// <remarks>
    /// The example of https://support.microsoft.com/en-us/office/xirr-function-de1242ec-6477-445b-b11b-a303ad9adc9d. Spreadsheet
    /// programs stop close to the rate, so only its first digits agree.
    /// </remarks>
    [Test]
    public async Task TheInternalRateOfReturnOfDatesIsThatOfTheReference()
    {
        var result = await RunAsync("""{"operation":"internal_rate_of_return","cash_flows":[-10000,2750,4250,3250,2750],"dates":["2008-01-01","2008-03-01","2008-10-30","2009-02-15","2009-04-01"],"day_count":"act/365"}""");
        var rate = result["rates"]!.AsArray().Single()!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((double)Number(rate, "rate"), Is.EqualTo(0.373362535).Within(5e-9));
            Assert.That(rate.Select(property => property.Key), Is.EqualTo(new[] { "rate", "rate_percent", "digits" }), "The rate counts per year already.");
            Assert.That(Text(result, "rates_count_per"), Is.EqualTo("year"));
        }
    }

    [Test]
    public async Task EveryRateIsListed()
    {
        var result = await RunAsync("""{"operation":"internal_rate_of_return","cash_flows":[-100,230,-132]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["rates"]!.AsArray().Select(rate => Text(rate!.AsObject(), "rate_percent")), Is.EqualTo(new[] { "10", "20" }));
            Assert.That(result["rates"]!.AsArray().Select(rate => Text(rate!.AsObject(), "exact")), Is.EqualTo(new[] { "1/10", "1/5" }));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "The cash flows change their sign 2 times, and 2 rates solve the equation. None of them alone tells whether the cash flows are worth it; their net present value at the rate which somebody asks for does." }));
        }
    }

    [Test]
    public async Task ARateWhereTheValueOnlyTouchesZeroIsFound()
    {
        var result = await RunAsync("""{"operation":"internal_rate_of_return","cash_flows":[-100,220,-121]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["rates"]!.AsArray().Select(rate => Text(rate!.AsObject(), "rate_percent")), Is.EqualTo(new[] { "10" }));
            Assert.That(result["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "The cash flows change their sign 2 times, so there could be several rates, but there is no other one above -100%." }));
        }
    }

    [TestCase("[-100,200,-132]", "less")]
    [TestCase("[100,-200,132]", "more")]
    public async Task WithoutARateTheResultSaysSo(string cashFlows, string expected)
    {
        var result = await RunAsync($$"""{"operation":"internal_rate_of_return","cash_flows":{{cashFlows}}}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["rates"]!.AsArray(), Is.Empty);
            Assert.That(result["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { $"There is no internal rate of return: at every rate above -100%, the cash flows are worth {expected} than 0." }));
        }
    }

    /// <remarks>
    /// Example 1 of the study https://commission.europa.eu/system/files/2016-11/aprc-examples-calculation_en.pdf: 200,000 less
    /// a fee of 4,000, and 240 payments. Its months are all equal, so its effective annual rate is the one of the periods.
    /// </remarks>
    [Test]
    public async Task ALoanIsWrittenWithItsRepetitions()
    {
        var result = await RunAsync("""{"operation":"internal_rate_of_return","cash_flows":[196000,-1432.86],"repetitions":[1,240],"periods_per_year":12}""");
        var rate = result["rates"]!.AsArray().Single()!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["number_of_cash_flows"]!.GetValue<int>(), Is.EqualTo(241));
            Assert.That(Text(result, "sum_of_cash_flows"), Is.EqualTo("-147886.4"));
            Assert.That(rate.Select(property => property.Key), Is.EqualTo(new[] { "rate", "rate_percent", "nominal_annual_rate_percent", "effective_annual_rate_percent", "digits" }));
            Assert.That(Rounded(rate, "effective_annual_rate_percent", 6), Is.EqualTo("6.434412"));
            Assert.That(Number(rate, "nominal_annual_rate_percent"), Is.EqualTo(Number(rate, "rate_percent") * 12).Within(1e-11m));
            Assert.That(rate["digits"]!.GetValue<int>(), Is.GreaterThanOrEqualTo(10));
        }
    }

    /// <remarks>
    /// The example of https://support.microsoft.com/en-us/office/rate-function-9f665657-4a7e-4bb7-a030-83fc59e748ce, and those of
    /// https://support.microsoft.com/en-us/office/pmt-function-0214da64-9a63-4996-bc20-214433fa6441 and
    /// https://support.microsoft.com/en-us/excel/functions/fv-function, whose results lead back to the rates they started from.
    /// </remarks>
    [TestCase(""" "number_of_payments":48,"payment":-200,"present_value":8000,"payment_timing":"end_of_period" """, "9.24", TestName = "RATE of a loan")]
    [TestCase(""" "number_of_payments":10,"payment":-1037.03,"present_value":10000,"payment_timing":"end_of_period" """, "8.00", TestName = "PMT at the end of each period")]
    [TestCase(""" "number_of_payments":10,"payment":-1030.16,"present_value":10000,"payment_timing":"beginning_of_period" """, "8.00", TestName = "PMT at the beginning of each period")]
    [TestCase(""" "number_of_payments":216,"payment":-129.08,"future_value":50000,"payment_timing":"end_of_period" """, "6.00", TestName = "PMT of a savings plan")]
    [TestCase(""" "number_of_payments":10,"payment":-200,"present_value":-500,"future_value":2581.40,"payment_timing":"beginning_of_period" """, "6.00", TestName = "FV of a savings plan")]
    [TestCase(""" "number_of_payments":12,"payment":-1000,"present_value":0,"future_value":12682.50,"payment_timing":"end_of_period" """, "12.00", TestName = "FV without an amount at the start")]
    public async Task TheInterestRateOfEqualPaymentsIsThatOfTheReference(string payments, string expectedPercent)
    {
        var result = await RunAsync($$"""{"operation":"interest_rate","cash_flows":[],"periods_per_year":12,{{payments}}}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rounded(result["rates"]!.AsArray().Single()!.AsObject(), "nominal_annual_rate_percent", 2), Is.EqualTo(expectedPercent));
            Assert.That(result["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
        }
    }

    [Test]
    public async Task AnInterestRateRepeatsThePayments()
    {
        var result = await RunAsync("""{"operation":"interest_rate","number_of_payments":1,"payment":-110,"present_value":100,"payment_timing":"end_of_period"}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "number_of_payments", "payment", "present_value", "future_value", "payment_timing", "rates", "rates_count_per", "complete", "formula", "assumptions", "verification" }));
            Assert.That(Text(result, "future_value"), Is.EqualTo("0"));
            Assert.That(Text(result["rates"]!.AsArray().Single()!.AsObject(), "exact"), Is.EqualTo("1/10"));
            Assert.That(Texts(result, "assumptions"), Is.EqualTo(new[] { "Each payment is due at the end of its period.", "The present value is due at the start, and the future value at the end of the last period." }));
        }
    }

    [Test]
    public async Task EqualPaymentsAreTheSameAsTheirList()
    {
        var equal = await RunAsync("""{"operation":"interest_rate","number_of_payments":3,"payment":-20,"present_value":100,"future_value":-50,"payment_timing":"beginning_of_period"}""");
        var list = await RunAsync("""{"operation":"internal_rate_of_return","cash_flows":[80,-20,-20,-50]}""");

        Assert.That(equal["rates"]!.ToJsonString(), Is.EqualTo(list["rates"]!.ToJsonString()));
    }

    /// <remarks>
    /// The examples 1, 2, 3, and 6 of the study https://commission.europa.eu/system/files/2016-11/aprc-examples-calculation_en.pdf: a
    /// credit of 200,000 with a fee of 4,000. The annex III of the directive (EU) 2023/2225 measures time by the same rule.
    /// </remarks>
    [TestCase("[196000,-1432.86]", "[1,240]", null, 12, "6.434412", "6.43", TestName = "240 months")]
    [TestCase("[196000,-1433.57]", "[1,240]", """["2012-01-12","2012-02-15"]""", 12, "6.434185", "6.43", TestName = "240 months after a leap year begins")]
    [TestCase("[196000,-1433.56]", "[1,240]", """["2013-01-12","2013-02-15"]""", 12, "6.434111", "6.43", TestName = "240 months in a common year")]
    [TestCase("[196000,-16541.86]", "[1,20]", """["2012-01-12","2012-02-15"]""", 1, "6.282070", "6.28", TestName = "20 years with days left over")]
    [TestCase("[196000,-1449.53]", "[1,240]", null, 12, "6.588554", "6.59", TestName = "240 months with a cost in every month")]
    [TestCase("[196000,-1432.86,-1532.86]", "[1,239,1]", null, 12, "6.436359", "6.44", TestName = "240 months with a cost at the end")]
    public async Task TheAnnualPercentageRateIsThatOfTheStudy(string cashFlows, string repetitions, string? dates, int periodsPerYear, string expectedPercent, string expectedRounded)
    {
        var result = await RunAsync($$"""{"operation":"annual_percentage_rate","cash_flows":{{cashFlows}},"repetitions":{{repetitions}},"dates":{{dates ?? "null"}},"periods_per_year":{{periodsPerYear}}}""");
        var rate = result["rates"]!.AsArray().Single()!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rate.Select(property => property.Key), Is.EqualTo(new[] { "annual_percentage_rate_percent", "rate", "rate_percent", "digits" }));
            Assert.That(Rounded(rate, "rate_percent", 6), Is.EqualTo(expectedPercent));
            Assert.That(Text(rate, "annual_percentage_rate_percent"), Is.EqualTo(expectedRounded));
            Assert.That(Text(result, "rates_count_per"), Is.EqualTo("year"));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
        }
    }

    /// <remarks>
    /// The examples of the directive 98/7/EC, https://eur-lex.europa.eu/legal-content/EN/TXT/?uri=CELEX:31998L0007, with whole
    /// months and years, which today's rule counts in the same way.
    /// </remarks>
    [TestCase("[1000,0,0,-1200]", 2, "12.92")]
    [TestCase("[950,0,0,-1200]", 2, "16.85")]
    [TestCase("[1000,-600,-600]", 1, "13.07")]
    public async Task TheAnnualPercentageRateIsThatOfTheDirective(string cashFlows, int periodsPerYear, string expected)
    {
        var result = await RunAsync($$"""{"operation":"annual_percentage_rate","cash_flows":{{cashFlows}},"periods_per_year":{{periodsPerYear}}}""");

        Assert.That(Text(result["rates"]!.AsArray().Single()!.AsObject(), "annual_percentage_rate_percent"), Is.EqualTo(expected));
    }

    [TestCase("[1000,-1100]", 1, "10.00", "in whole years.")]
    [TestCase("[1000,-1000]", 12, "0.00", "in whole equal months.")]
    [TestCase("[1000,-1002]", 52, "10.95", "in whole weeks, of which a year has 52.")]
    public async Task AnAnnualPercentageRateSaysHowItCountsTime(string cashFlows, int periodsPerYear, string expected, string expectedTime)
    {
        var result = await RunAsync($$"""{"operation":"annual_percentage_rate","cash_flows":{{cashFlows}},"periods_per_year":{{periodsPerYear}}}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result["rates"]!.AsArray().Single()!.AsObject(), "annual_percentage_rate_percent"), Is.EqualTo(expected));
            Assert.That(Texts(result, "assumptions"), Is.EqualTo(new[]
            {
                "The first cash flow is due at the start, and each further one is due one period after the one before.",
                $"Time is counted as the law of the European Union demands: {expectedTime}",
                "The rate covers exactly these cash flows. The tool does not check whether all costs are among them which the law counts.",
                "For a credit whose amounts, dates, or duration are still open, the law has assumptions of its own, which the tool does not make.",
            }));
        }
    }

    [Test]
    public async Task RepeatedCashFlowsWithDatesFollowTheirRhythm()
    {
        var repeated = await RunAsync("""{"operation":"net_present_value","cash_flows":[-300,100],"repetitions":[1,3],"dates":["2027-01-01","2027-01-31"],"day_count":"act/act","periods_per_year":12,"discount_rate":"0.05"}""");
        var written = await RunAsync("""{"operation":"net_present_value","cash_flows":[-300,100,100,100],"dates":["2027-01-01","2027-01-31","2027-02-28","2027-03-31"],"day_count":"act/act","discount_rate":"0.05"}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(repeated, "last_date"), Is.EqualTo("2027-03-31"), "The last day of a month stays the last day.");
            Assert.That(Text(repeated, "net_present_value"), Is.EqualTo(Text(written, "net_present_value")));
        }
    }

    [Test]
    public async Task ARateOfAlmostMinusOneIsNamedAsSuch()
    {
        var result = await RunAsync("""{"operation":"internal_rate_of_return","cash_flows":[-1000,1]}""");

        Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "A rate below -99% solves the equation, but hardly has a meaning." }));
    }

    [Test]
    public async Task EmptyOptionalListsCountAsLeftOut()
    {
        var result = await RunAsync("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"repetitions":[],"dates":[],"day_count":null}""");

        Assert.That(Text(result["rates"]!.AsArray().Single()!.AsObject(), "exact"), Is.EqualTo("1/10"));
    }

    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[100,200]}""", "Argument 'cash_flows' has no amount below 0. Money received is positive and money paid negative, and the operation 'internal_rate_of_return' needs both, such as [-10000, 3000, 4200, 6800].")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[0,-200]}""", "Argument 'cash_flows' has no amount above 0. Money received is positive and money paid negative, and the operation 'internal_rate_of_return' needs both, such as [-10000, 3000, 4200, 6800].")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[]}""", "Argument 'cash_flows' is empty, but the operation 'internal_rate_of_return' needs the amounts.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"repetitions":[1]}""", "Argument 'repetitions' has 1 values and argument 'cash_flows' has 2, but every amount has one value in each of them.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"dates":["2027-01-01","2027-02-01","2027-03-01"],"day_count":"act/365"}""", "Argument 'dates' has 3 values and argument 'cash_flows' has 2, but every amount has one value in each of them.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,1],"repetitions":[1,1200]}""", "The arguments stand for 1201 cash flows, each repetition counted, but the tool takes at most 1200.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"dates":["2027-01-01","2027-02-01"]}""", "Argument 'day_count' is required together with 'dates', since the result depends on it: it says how days become years, e.g., act/365 as the functions XNPV and XIRR of spreadsheet programs count.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"day_count":"act/365"}""", "Argument 'day_count' is only used together with 'dates'. Leave it out for cash flows one period apart.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"dates":["2027-02-01","2027-01-01"],"day_count":"act/365"}""", "Argument 'dates' has the date 2027-01-01 before the first one, 2027-02-01. The first cash flow is the earliest one; the others may stand in any order.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"dates":["2027-01-01","2027-02-01"],"day_count":"act/365","periods_per_year":12}""", "Argument 'periods_per_year' is only used together with 'dates' when an amount repeats, since a rate with dates always counts per year. Leave it out.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,20],"repetitions":[1,6],"dates":["2027-01-01","2027-02-01"],"day_count":"act/365"}""", "Argument 'periods_per_year' is required together with 'dates' when an amount repeats: it says how far apart the repeated cash flows lie, e.g., 12 for a month.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,20],"repetitions":[1,6],"dates":["2027-01-01","2027-02-01"],"day_count":"act/365","periods_per_year":5}""", "Argument 'periods_per_year' was 5, but has to be 1, 2, 3, 4, 6, 12, 13, 26, or 52 together with 'dates' when an amount repeats: it says how far apart the repeated cash flows lie, e.g., 12 for a month.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,110],"discount_rate":"0.05"}""", "Argument 'discount_rate' is not used by the operation 'internal_rate_of_return'. Leave it out.")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":"0.05","periods_per_year":12}""", "Argument 'periods_per_year' is not used for a net present value without 'dates', since 'discount_rate' counts per period: 6% per year are \"0.06/12\" per month as a nominal rate, and \"1.06^(1/12) - 1\" as an effective one. Leave it out.")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":"3.5"}""", "Argument 'discount_rate' was \"3.5\", i.e., 350%. A rate is a fraction of at most 1, which is 100%: 3.5% is 0.035.")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":-1}""", "Argument 'discount_rate' was -1, but a rate has to be above -1, i.e., above -100%.")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":"3.5%"}""", "Argument 'discount_rate' was \"3.5%\", but a rate is written as a fraction without a percent sign: 3.5% is 0.035.")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":["0.05"]}""", "Argument 'discount_rate' must be a number or a formula for one, such as \"0.05\" or \"0.06/12\", but was [\"0.05\"]. Leave it out for any operation but net_present_value.")]
    [TestCase("""{"operation":"interest_rate","cash_flows":[],"number_of_payments":48,"payment":200,"present_value":8000,"payment_timing":"end_of_period"}""", "The arguments 'payment', 'present_value', and 'future_value' have no negative amount. Money received is positive and money paid negative, and an interest rate needs both, such as a present_value of 8000 and a payment of -200 for a loan.")]
    [TestCase("""{"operation":"interest_rate","cash_flows":[],"number_of_payments":48,"payment":-200,"present_value":8000}""", "Argument 'payment_timing' is required for the operation 'interest_rate': it says whether each payment is due at the end of its period, as for nearly every loan, or at its beginning, and the rate depends on it.")]
    [TestCase("""{"operation":"interest_rate","cash_flows":[],"payment":-200,"present_value":8000,"payment_timing":"end_of_period"}""", "Argument 'number_of_payments' is required for the operation 'interest_rate': it says how many equal payments there are.")]
    [TestCase("""{"operation":"interest_rate","cash_flows":[8000,-200],"number_of_payments":48,"payment":-200,"present_value":8000,"payment_timing":"end_of_period"}""", "Argument 'cash_flows' is not used by the operation 'interest_rate'. Leave it out.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[8000,-9000],"present_value":8000}""", "Argument 'present_value' is not used by the operation 'internal_rate_of_return'. Leave it out.")]
    [TestCase("""{"operation":"annual_percentage_rate","cash_flows":[1000,-1100]}""", "Argument 'periods_per_year' is required for the operation 'annual_percentage_rate': it says how often payments are due, e.g., 12 for every month, which decides whether whole years, months, or weeks are counted.")]
    [TestCase("""{"operation":"annual_percentage_rate","cash_flows":[1000,-1100],"periods_per_year":5}""", "Argument 'periods_per_year' was 5, but has to be 1, 2, 3, 4, 6, 12, 13, 26, or 52 for an annual percentage rate, since the law counts whole years, months, or weeks.")]
    [TestCase("""{"operation":"annual_percentage_rate","cash_flows":[1000,-1100],"dates":["2027-01-01","2027-02-01"],"periods_per_year":12,"day_count":"act/365"}""", "Argument 'day_count' is not used by the operation 'annual_percentage_rate'. Leave it out.")]
    [TestCase("""{"operation":"annual_percentage_rate","cash_flows":[1000,1100],"periods_per_year":12}""", "Argument 'cash_flows' has no amount below 0. Money received is positive and money paid negative, and the operation 'annual_percentage_rate' needs both, such as [-10000, 3000, 4200, 6800].")]
    public async Task WhatDoesNotFitTogetherIsRefused(string argumentsJson, string expected)
    {
        Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(TOOL, argumentsJson, Context()), Is.EqualTo(expected));
    }

    [Test]
    public void ANetPresentValueNeedsItsRate() => Assert.That(async () => await TOOL.DescribeCallAsync(Arguments("""{"operation":"net_present_value","cash_flows":[-100,110]}"""), Context()), Throws.ArgumentException.With.Message.Contains("'discount_rate'"));

    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":"7/2"}""", "Argument 'discount_rate' is '7/2', i.e., 3.5, i.e., 350%. A rate is a fraction of at most 1, which is 100%: 3.5% is 0.035.")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":"r/12"}""", "Argument 'discount_rate' contains the variable 'r', but has to be a number or a formula without variables.")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-100,110],"discount_rate":"sqrt(-1)"}""", "Argument 'discount_rate' is 'sqrt(-1)', whose value cannot be computed as a real number with enough digits.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-100,100],"dates":["2027-01-01","2027-01-01"],"day_count":"act/365"}""", "The cash flows cancel each other out at every point in time, so they are worth 0 at every rate, and none of them is the internal rate of return.")]
    public void WhatOnlyTheComputationFindsIsStatedToTheModel(string argumentsJson, string expected) =>
        Assert.That(async () => await RunAsync(argumentsJson), Throws.TypeOf<MathComputationException>().With.Message.EqualTo(expected));

    private static async Task<JsonObject> RunAsync(string argumentsJson)
    {
        var context = Context();
        var result = await TOOL.ExecuteAsync(Arguments(argumentsJson), new()
        {
            Definition = TOOL.GetDefinition(),
            ChatThread = context.ChatThread,
            Provider = context.Provider,
            SettingsManager = context.SettingsManager,
            SettingsValues = context.SettingsValues,
        });

        return result.JsonContent!.AsObject();
    }

    private static string Text(JsonObject result, string key) => result[key]!.GetValue<string>();

    private static IEnumerable<string> Texts(JsonObject result, string key) => result[key]!.AsArray().Select(text => text!.GetValue<string>());

    private static decimal Number(JsonObject result, string key) => decimal.Parse(Text(result, key), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static string Rounded(JsonObject result, string key, int decimals) => Math.Round(Number(result, key), decimals, MidpointRounding.AwayFromZero).ToString($"F{decimals}", CultureInfo.InvariantCulture);
}