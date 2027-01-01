using System.Text.Json.Nodes;

using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks what amortization_schedule tells the model and stores for the user, and what it refuses. RepaymentScheduleTests check the numbers against published schedules.
/// </summary>
[TestFixture]
public sealed class AmortizationScheduleToolTests
{
    private const string LOAN = "\"loan_amount\":200000,\"annual_rate\":\"0.035\",\"periods_per_year\":12,\"repayment\":\"equal_payments\",\"payment_timing\":\"end_of_period\",\"rounding\":\"cents\",\"currency\":\"EUR\"";

    private const string NO_EXTRA_PAYMENTS = "\"extra_payment_periods\":[],\"extra_payment_amounts\":[]";

    private static readonly AmortizationScheduleTool TOOL = new(new MathComputationService(NullLogger<MathComputationService>.Instance));

    private TemporaryResultPlace place = null!;

    [SetUp]
    public void CreatePlace() => this.place = new();

    [TearDown]
    public void DeletePlace() => this.place.Dispose();

    /// <remarks>
    /// The numbers were computed a second time with the decimals of Python.
    /// </remarks>
    [Test]
    public async Task TheModelReadsTheSumsAndNotEveryRow()
    {
        var execution = await RunAsync($"{{{LOAN},{NO_EXTRA_PAYMENTS},\"number_of_payments\":300}}", this.place.Store);
        var result = execution.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[]
            {
                "loan_amount", "annual_rate", "periods_per_year", "repayment", "payment_timing", "rounding", "currency", "number_of_payments", "payment", "last_payment", "total_interest", "total_paid",
                "remaining_balance", "years", "formula", "assumptions", "stored_result", "first_row", "last_row", "verification",
            }));
            Assert.That(Text(result, "payment"), Is.EqualTo("1001.25"));
            Assert.That(Text(result, "last_payment"), Is.EqualTo("999.84"));
            Assert.That(Text(result, "total_interest"), Is.EqualTo("100373.59"));
            Assert.That(Text(result, "total_paid"), Is.EqualTo("300373.59"));
            Assert.That(Text(result, "remaining_balance"), Is.EqualTo("0"));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("loan_payment"));
            Assert.That(result["first_row"]!.ToJsonString(), Is.EqualTo("""{"number":"1","opening_balance":"200000","payment":"1001.25","interest":"583.33","principal":"417.92","closing_balance":"199582.08"}"""));
            Assert.That(result["last_row"]!.ToJsonString(), Is.EqualTo("""{"number":"300","opening_balance":"996.93","payment":"999.84","interest":"2.91","principal":"996.93","closing_balance":"0"}"""));
            Assert.That(Row(result["years"]!, ^1)[0], Is.EqualTo("25"));
            Assert.That(Text(result, "stored_result"), Is.EqualTo(execution.StoredResults.Single().Id));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
            Assert.That(Texts(result, "assumptions"), Is.EqualTo(new[]
            {
                "Every period bears 1/12 of the annual rate, which is a nominal one, however many days it has.",
                "Each payment is due at the end of its period, so the first one is due one period after the loan was paid out.",
                "Every amount is rounded to 2 decimal places, where 5 is rounded up.",
                "The last payment takes what is left, so it differs from the others.",
            }));
        }
    }

    [Test]
    public async Task TheUserGetsEveryRowWithDatesAndCurrency()
    {
        var execution = await RunAsync($"{{{LOAN},{NO_EXTRA_PAYMENTS},\"number_of_payments\":300,\"first_payment_date\":\"2027-10-31\"}}", this.place.Store);
        var result = execution.JsonContent!.AsObject();
        await using var reader = await this.place.Store.OpenAsync(execution.StoredResults.Single(), CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.Header.Columns!.Select(column => $"{column!.Name}|{column.TypeName}|{column.Format}"), Is.EqualTo(new[]
            {
                "No.|number|0", "Due date|date|", "Opening balance|number|#,##0.00 €", "Payment|number|#,##0.00 €", "Interest|number|#,##0.00 €", "Principal|number|#,##0.00 €", "Closing balance|number|#,##0.00 €",
            }));
            Assert.That(rows, Has.Count.EqualTo(300));
            Assert.That(rows.Select(row => row.Cells![1]).Take(5), Is.EqualTo(new[] { "2027-10-31", "2027-11-30", "2027-12-31", "2028-01-31", "2028-02-29" }), "The end of a month stays the end of a month.");
            Assert.That(rows[^1].Cells, Is.EqualTo(new[] { "300", "2052-09-30", "996.93", "999.84", "2.91", "996.93", "0" }));
            Assert.That(Text(result, "last_payment_date"), Is.EqualTo("2052-09-30"));
            Assert.That(Texts(result["years"]!.AsObject(), "columns"), Is.EqualTo(new[] { "calendar_year", "payments", "interest", "principal", "closing_balance" }));
            Assert.That(Row(result["years"]!, 0), Is.EqualTo(new[] { "2027", "3003.75", "1746.33", "1257.42", "198742.58" }));
            Assert.That(Row(result["years"]!, 1), Is.EqualTo(new[] { "2028", "12015", "6874.05", "5140.95", "193601.63" }));
            Assert.That(Row(result["years"]!, ^1), Is.EqualTo(new[] { "2052", "9009.84", "129.98", "8879.86", "0" }));
        }
    }

    [Test]
    public async Task ABalanceRemainsAtTheEndOfAFixedInterestPeriod()
    {
        var result = await ResultOfAsync($$"""{"loan_amount":300000,"annual_rate":0.04,"periods_per_year":12,"repayment":"equal_payments","payment_timing":"end_of_period","rounding":"cents",{{NO_EXTRA_PAYMENTS}},"initial_repayment_rate":0.02,"number_of_payments":120}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "initial_repayment_rate"), Is.EqualTo("0.02"));
            Assert.That(Text(result, "payment"), Is.EqualTo("1500"));
            Assert.That(Text(result, "remaining_balance"), Is.EqualTo("226375.13"));
            Assert.That(Text(result, "total_interest"), Is.EqualTo("106375.13"));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("loan_payment_from_initial_repayment"));
            Assert.That(Texts(result, "issues"), Does.Contain("The 120 payments do not pay the loan off: 226375.13 is still owed after the last one."));
            Assert.That(Texts(result, "assumptions"), Has.None.Contains("The last payment takes"));
        }
    }

    [Test]
    public async Task APaymentFromTheInitialRepaymentIsRounded()
    {
        var result = await ResultOfAsync($"{{{LOAN},{NO_EXTRA_PAYMENTS},\"initial_repayment_rate\":\"0.02\"}}");

        Assert.That(Text(result, "payment"), Is.EqualTo("916.67"));
    }

    [Test]
    public async Task ExtraPaymentsShortenTheTerm()
    {
        var execution = await RunAsync($"{{{LOAN},\"extra_payment_periods\":[24,12,36,300],\"extra_payment_amounts\":[5000,5000,5000,100],\"number_of_payments\":300}}", this.place.Store);
        var result = execution.JsonContent!.AsObject();
        await using var reader = await this.place.Store.OpenAsync(execution.StoredResults.Single(), CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["number_of_payments"]!.GetValue<int>(), Is.EqualTo(269));
            Assert.That(Text(result, "last_payment"), Is.EqualTo("4.95"));
            Assert.That(Text(result, "total_interest"), Is.EqualTo("83339.95"));
            Assert.That(Text(result, "total_extra_payments"), Is.EqualTo("15000"));
            Assert.That(Text(result, "total_paid"), Is.EqualTo("283339.95"));
            Assert.That(reader.Header.Columns!.Select(column => column!.Name), Is.EqualTo(new[] { "No.", "Opening balance", "Payment", "Interest", "Principal", "Extra payment", "Closing balance" }));
            Assert.That(rows[11].Cells, Is.EqualTo(new[] { "12", "195335.28", "1001.25", "569.73", "431.52", "5000", "189903.76" }));
            Assert.That(Texts(result["years"]!.AsObject(), "columns"), Is.EqualTo(new[] { "year_of_loan", "payments", "interest", "principal", "extra_payments", "closing_balance" }));
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "The loan is paid off with payment 269, before all 300 payments are due.", "Of the extra payment of 100 with payment 300, nothing is needed to pay the loan off." }));
        }
    }

    [Test]
    public async Task AnExtraPaymentIsCutToWhatIsOwed()
    {
        var result = await ResultOfAsync("""{"loan_amount":1000,"annual_rate":0,"periods_per_year":1,"repayment":"equal_principal","payment_timing":"end_of_period","rounding":"cents","number_of_payments":4,"extra_payment_periods":[2],"extra_payment_amounts":[900]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ContainsKey("years"), Is.False, "Every row is a year already.");
            Assert.That(result.ContainsKey("payment"), Is.False, "The payments differ from each other.");
            Assert.That(result.ContainsKey("formula"), Is.False);
            Assert.That(Row(result["schedule"]!, ^1), Is.EqualTo(new[] { "2", "750", "250", "0", "250", "500", "0" }));
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "The loan is paid off with payment 2, before all 4 payments are due.", "Of the extra payment of 900 with payment 2, only 500 is needed to pay the loan off." }));
        }
    }

    [Test]
    public async Task ALoanWithInterestOnlyIsRepaidAtTheEnd()
    {
        var result = await ResultOfAsync($$"""{"loan_amount":10000,"annual_rate":"0.05","periods_per_year":1,"repayment":"interest_only","payment_timing":"end_of_period","rounding":"none",{{NO_EXTRA_PAYMENTS}},"number_of_payments":3}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["schedule"]!["rows"]!.ToJsonString(), Is.EqualTo("""[["1","10000","500","500","0","10000"],["2","10000","500","500","0","10000"],["3","10000","10500","500","10000","0"]]"""));
            Assert.That(Texts(result, "assumptions"), Is.EqualTo(new[]
            {
                "Every period bears the whole annual rate, which is a nominal one.",
                "Each payment is due at the end of its period, so the first one is due one period after the loan was paid out.",
                "No amount is rounded, so amounts which somebody rounded in every step differ a little.",
                "The last payment repays the whole loan.",
            }));
        }
    }

    [Test]
    public async Task APaymentInAdvanceBeginsWithoutInterest()
    {
        var result = await ResultOfAsync($$"""{"loan_amount":10000,"annual_rate":"0.08","periods_per_year":12,"repayment":"equal_payments","payment_timing":"beginning_of_period","rounding":"none",{{NO_EXTRA_PAYMENTS}},"number_of_payments":10}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "payment"), Does.StartWith("1030.16"), "The example of the function PMT of Excel.");
            Assert.That(Text(result, "payment"), Has.Length.EqualTo(16), "Without rounding, 15 digits are shown.");
            Assert.That(Row(result["schedule"]!, 0)[3], Is.EqualTo("0"));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("loan_payment_due"));
        }
    }

    [Test]
    public async Task AShortScheduleComesAlongWithItsTable()
    {
        var atTheLimit = (await RunAsync(ShortLoan(ScheduleAnswer.MAX_ROWS_NEXT_TO_TABLE), this.place.Store)).JsonContent!.AsObject();
        var above = (await RunAsync(ShortLoan(ScheduleAnswer.MAX_ROWS_NEXT_TO_TABLE + 1), this.place.Store)).JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(atTheLimit["schedule"]!["rows"]!.AsArray(), Has.Count.EqualTo(ScheduleAnswer.MAX_ROWS_NEXT_TO_TABLE));
            Assert.That(atTheLimit.ContainsKey("stored_result"), Is.True);
            Assert.That(above.ContainsKey("schedule"), Is.False);
            Assert.That(above.ContainsKey("first_row"), Is.True);
            Assert.That(above.ContainsKey("issues"), Is.False, "The user sees all rows.");
        }
    }

    /// <summary>
    /// An assistant stores nothing, so the model has to write the schedule itself.
    /// </summary>
    [Test]
    public async Task WithoutAStoreTheModelGetsTheRowsOfAShortSchedule()
    {
        var atTheLimit = await ResultOfAsync(ShortLoan(ScheduleAnswer.MAX_ROWS_WITHOUT_TABLE));
        var above = await ResultOfAsync(ShortLoan(ScheduleAnswer.MAX_ROWS_WITHOUT_TABLE + 1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(atTheLimit["schedule"]!["rows"]!.AsArray(), Has.Count.EqualTo(ScheduleAnswer.MAX_ROWS_WITHOUT_TABLE));
            Assert.That(atTheLimit.ContainsKey("issues"), Is.False);
            Assert.That(above.ContainsKey("schedule"), Is.False);
            Assert.That(Texts(above, "issues"), Is.EqualTo(new[] { "The schedule has 61 rows, and without a stored table, the tool returns at most 60. So only the first and the last one are here." }));
        }
    }

    [Test]
    public async Task ATableWhichCannotBeStoredIsNamed()
    {
        var execution = await RunAsync(ShortLoan(ScheduleAnswer.MAX_ROWS_WITHOUT_TABLE), new(this.place, NullLogger.Instance, maxFileBytes: 100));
        var result = execution.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(execution.StoredResults, Is.Empty);
            Assert.That(result["schedule"]!["rows"]!.AsArray(), Has.Count.EqualTo(ScheduleAnswer.MAX_ROWS_WITHOUT_TABLE));
            Assert.That(Texts(result, "issues").Single(), Does.StartWith("The table was not stored, so no ID names it. A stored result takes up at most"));
        }
    }

    [Test]
    public async Task OnlyTheFirstYearsAreListed()
    {
        var result = await ResultOfAsync($$"""{"loan_amount":1000000,"annual_rate":"0.01","periods_per_year":12,"repayment":"equal_payments","payment_timing":"end_of_period","rounding":"cents",{{NO_EXTRA_PAYMENTS}},"number_of_payments":1200}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["years"]!["rows"]!.AsArray(), Has.Count.EqualTo(40));
            Assert.That(Texts(result, "issues"), Does.Contain("'years' has only the first 40 of 100 years."));
        }
    }

    [TestCase("JPY", "0", "916667", "¥#,##0")]
    [TestCase("KWD", "0", "916.667", "#,##0.000 \"KWD\"")]
    [TestCase("CLF", "0", "916.6667", "#,##0.0000 \"CLF\"")]
    [TestCase("usd", "0", "916.67", "$#,##0.00")]
    [TestCase(" GBP ", "0", "916.67", "£#,##0.00")]
    public async Task TheRoundingFollowsTheCurrency(string currency, string rate, string expectedPayment, string expectedFormat)
    {
        var amount = currency is "JPY" ? "11000004" : "11000";
        var execution = await RunAsync($$"""{"loan_amount":{{amount}},"annual_rate":{{rate}},"periods_per_year":12,"repayment":"equal_payments","payment_timing":"end_of_period","rounding":"cents","currency":"{{currency}}",{{NO_EXTRA_PAYMENTS}},"number_of_payments":12}""", this.place.Store);
        await using var reader = await this.place.Store.OpenAsync(execution.StoredResults.Single(), CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(execution.JsonContent!.AsObject(), "payment"), Is.EqualTo(expectedPayment));
            Assert.That(reader.Header.Columns![1]!.Format, Is.EqualTo(expectedFormat));
        }
    }

    [TestCase("\"loan_amount\":0", "Argument 'loan_amount' has to be above 0. The loan and its payments are both written as positive amounts.")]
    [TestCase("\"loan_amount\":200000.005", "Argument 'loan_amount' has the amount 200000.005, but with the rounding 'cents', an amount in EUR has at most 2 decimal places.")]
    [TestCase("\"annual_rate\":\"3.5\"", "Argument 'annual_rate' was \"3.5\", i.e., 350%. A rate is a fraction of at most 1, which is 100%: 3.5% is 0.035.")]
    [TestCase("\"annual_rate\":null", "Missing required argument 'annual_rate'.")]
    [TestCase("\"payment_timing\":null", "Missing required argument 'payment_timing'. It must be one of end_of_period, beginning_of_period.")]
    [TestCase("\"rounding\":null", "Missing required argument 'rounding'. It must be one of cents, none.")]
    [TestCase("\"periods_per_year\":0", "Argument 'periods_per_year' must be a whole number from 1 to 366, but was 0.")]
    [TestCase("\"periods_per_year\":10,\"first_payment_date\":\"2027-01-31\"", "With 'first_payment_date', argument 'periods_per_year' has to be 1, 2, 3, 4, 6, 12, 13, 26, or 52, but was 10. Any other number leaves open when the payments after the first one are due.")]
    [TestCase("\"number_of_payments\":null", "The loan has neither 'number_of_payments' nor 'payment' nor 'initial_repayment_rate', so nothing says how it is paid off. At least one of them is required for the repayment 'equal_payments'.")]
    [TestCase("\"number_of_payments\":1201", "Argument 'number_of_payments' must be a whole number from 1 to 1,200, but was 1201. Leave it out when the payments go on until the loan is paid off.")]
    [TestCase("\"payment\":1000,\"initial_repayment_rate\":0.02", "Both 'payment' and 'initial_repayment_rate' were given, but the payment follows from the initial repayment. Only one of them can be used.")]
    [TestCase("\"payment\":-1000", "Argument 'payment' has to be above 0. The loan and its payments are both written as positive amounts.")]
    [TestCase("\"payment\":916.6667", "Argument 'payment' has the amount 916.6667, but with the rounding 'cents', an amount in EUR has at most 2 decimal places.")]
    [TestCase("\"repayment\":\"equal_principal\",\"payment\":1000", "Argument 'payment' is not used by the repayment 'equal_principal'. Leave it out.")]
    [TestCase("\"repayment\":\"interest_only\",\"number_of_payments\":null", "Argument 'number_of_payments' is required for the repayment 'interest_only': it says how many payments repay the loan.")]
    [TestCase("\"repayment\":\"interest_only\",\"payment_timing\":\"beginning_of_period\"", "The repayment 'interest_only' goes only with the payment_timing 'end_of_period', since the payments are the interest of the period before them.")]
    [TestCase("\"extra_payment_periods\":[12]", "Argument 'extra_payment_periods' has 1 values and argument 'extra_payment_amounts' has 0, but every extra payment has one value in each of them.")]
    [TestCase("\"extra_payment_periods\":[12,12],\"extra_payment_amounts\":[1,2]", "Argument 'extra_payment_periods' names the payment 12 twice, but each payment has at most one extra payment.")]
    [TestCase("\"extra_payment_periods\":[12],\"extra_payment_amounts\":[-5000]", "Every value of argument 'extra_payment_amounts' has to be above 0, but the one for payment 12 was -5000.")]
    [TestCase("\"extra_payment_periods\":[301],\"extra_payment_amounts\":[5000]", "Every value of argument 'extra_payment_periods' must be a whole number from 1 to 300, but value 1 was 301.")]
    [TestCase("\"currency\":\"$\"", "Argument 'currency' must be the code of a currency, which has three letters, such as EUR, but was \"$\". Leave it out when nobody named the currency.")]
    public async Task ALoanWhoseTermsDoNotFitIsRefused(string changedArguments, string expected)
    {
        var arguments = JsonNode.Parse($"{{{LOAN},{NO_EXTRA_PAYMENTS},\"number_of_payments\":300}}")!.AsObject();
        foreach (var (key, value) in JsonNode.Parse($"{{{changedArguments}}}")!.AsObject())
            arguments[key] = value?.DeepClone();

        Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(TOOL, arguments.ToJsonString(), Context()), Is.EqualTo(expected));
    }

    [Test]
    public void APaymentBelowTheInterestIsRefused() => Assert.That(
        async () => await ResultOfAsync($"{{{LOAN},{NO_EXTRA_PAYMENTS},\"payment\":500}}"),
        Throws.TypeOf<MathComputationException>().With.Message.EqualTo("The payment of 500 is not higher than the interest of 583.33 due with payment 1, so it never pays the loan off."));

    private static string ShortLoan(int numberOfPayments) => $$"""{"loan_amount":5000,"annual_rate":"0.06","periods_per_year":12,"repayment":"equal_payments","payment_timing":"end_of_period","rounding":"cents",{{NO_EXTRA_PAYMENTS}},"number_of_payments":{{numberOfPayments}}}""";

    private static async Task<JsonObject> ResultOfAsync(string argumentsJson) => (await RunAsync(argumentsJson, null)).JsonContent!.AsObject();

    private static async Task<ToolExecutionResult> RunAsync(string argumentsJson, CalculationResultStore? store)
    {
        var context = Context();
        return await TOOL.ExecuteAsync(Arguments(argumentsJson), new()
        {
            Definition = TOOL.GetDefinition(),
            ChatThread = context.ChatThread,
            Provider = context.Provider,
            SettingsManager = context.SettingsManager,
            SettingsValues = context.SettingsValues,
            CalculationResults = store,
            ToolCallId = "call-1",
        });
    }

    private static string Text(JsonObject result, string key) => result[key]!.GetValue<string>();

    private static IEnumerable<string> Texts(JsonObject result, string key) => result[key]!.AsArray().Select(text => text!.GetValue<string>());

    private static List<string> Row(JsonNode table, Index index) => [..table["rows"]!.AsArray().ToList()[index]!.AsArray().Select(cell => cell!.GetValue<string>())];
}
