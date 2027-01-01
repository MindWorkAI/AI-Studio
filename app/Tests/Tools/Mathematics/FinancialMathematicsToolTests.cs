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