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
/// Checks what depreciation_schedule tells the model and stores for the user, and what it refuses. DepreciationScheduleTests check the numbers against the functions of a spreadsheet program.
/// </summary>
[TestFixture]
public sealed class DepreciationScheduleToolTests
{
    private const string MACHINE = "\"cost\":30000,\"residual_value\":7500,\"useful_life\":10,\"method\":\"straight_line\",\"months_in_first_year\":12,\"rounding\":\"cents\",\"outputs\":[]";

    private static readonly DepreciationScheduleTool TOOL = new(new MathComputationService(NullLogger<MathComputationService>.Instance));

    private TemporaryResultPlace place = null!;

    [SetUp]
    public void CreatePlace() => this.place = new();

    [TearDown]
    public void DeletePlace() => this.place.Dispose();

    /// <summary>
    /// The example of the function SLN of Excel.
    /// </summary>
    [Test]
    public async Task TheModelReadsTheConventionsAndTheRows()
    {
        var execution = await RunAsync($"{{{MACHINE}}}", this.place.Store);
        var result = execution.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[]
            {
                "cost", "residual_value", "method", "useful_life_in_months", "rounding", "depreciation_of_a_full_year", "total_depreciation", "final_book_value", "formula", "assumptions", "stored_result", "schedule",
                "verification",
            }));
            Assert.That(Text(result, "depreciation_of_a_full_year"), Is.EqualTo("2250"));
            Assert.That(Text(result, "total_depreciation"), Is.EqualTo("22500"));
            Assert.That(Text(result, "final_book_value"), Is.EqualTo("7500"));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("straight_line_depreciation"));
            Assert.That(Texts(result["schedule"]!.AsObject(), "columns"), Is.EqualTo(new[] { "year", "opening_book_value", "depreciation", "closing_book_value" }));
            Assert.That(Row(result, 0), Is.EqualTo(new[] { "1", "30000", "2250", "27750" }));
            Assert.That(Row(result, ^1), Is.EqualTo(new[] { "10", "9750", "2250", "7500" }));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
            Assert.That(Texts(result, "assumptions"), Is.EqualTo(new[]
            {
                "Every year counts as a full one.",
                "Every amount is rounded to 2 decimal places, where 5 is rounded up.",
                "No tax law was applied: neither the useful life nor the rate was compared with what a tax office accepts.",
            }));
        }
    }

    [Test]
    public async Task TheUserGetsATableWithYearsAndCurrency()
    {
        var execution = await RunAsync("""{"cost":300000,"residual_value":0,"useful_life":33.33,"method":"straight_line","months_in_first_year":3,"rounding":"cents","outputs":[],"first_year":2027,"currency":"EUR"}""", this.place.Store);
        var result = execution.JsonContent!.AsObject();
        await using var reader = await this.place.Store.OpenAsync(execution.StoredResults.Single(), CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.Header.Columns!.Select(column => $"{column!.Name}|{column.TypeName}|{column.Format}"), Is.EqualTo(new[] { "Year|number|0", "Months|number|0", "Book value at the start|number|#,##0.00 €", "Depreciation|number|#,##0.00 €", "Book value at the end|number|#,##0.00 €" }));
            Assert.That(rows, Has.Count.EqualTo(35));
            Assert.That(rows[0].Cells, Is.EqualTo(new[] { "2027", "3", "300000", "2250", "297750" }));
            Assert.That(rows[1].Cells, Is.EqualTo(new[] { "2028", "12", "297750", "9000", "288750" }));
            Assert.That(rows[^1].Cells, Is.EqualTo(new[] { "2061", "1", "750", "750", "0" }));
            Assert.That(result["useful_life_in_months"]!.GetValue<int>(), Is.EqualTo(400));
            Assert.That(result.ContainsKey("schedule"), Is.False, "35 years are too many next to a stored table.");
            Assert.That(result["last_row"]!["year"]!.GetValue<string>(), Is.EqualTo("2061"));
            Assert.That(Texts(result, "assumptions").First(), Is.EqualTo("The first year counts with 3 of its 12 months, and the last one with 1. Such a year takes as many twelfths of a full one."));
        }
    }

    [Test]
    public async Task TheChangeToEvenYearsIsNamed()
    {
        var result = await ResultOfAsync("""{"cost":10000,"residual_value":0,"useful_life":5,"method":"declining_balance_then_straight_line","months_in_first_year":12,"rounding":"cents","outputs":[],"rate":0.3,"first_year":2027}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["first_straight_line_year"]!.GetValue<int>(), Is.EqualTo(2029));
            Assert.That(result.ContainsKey("depreciation_of_a_full_year"), Is.False);
            Assert.That(Row(result, 2), Is.EqualTo(new[] { "2029", "4900", "1633.33", "3266.67" }));
            Assert.That(Texts(result, "assumptions"), Does.Contain("From year 2029 on, the book value is spread evenly over the months which are left, since this takes more than the rate."));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("declining_balance_book_value"));
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    [Test]
    public async Task ARateFromTheResidualValueIsNamed()
    {
        var result = await ResultOfAsync("""{"cost":1000000,"residual_value":100000,"useful_life":6,"method":"declining_balance","months_in_first_year":12,"rounding":"none","outputs":[]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "rate"), Does.StartWith("0.3187"), "The function DB of Excel rounds it to 0.319.");
            Assert.That(Text(result, "final_book_value"), Is.EqualTo("100000"));
            Assert.That(result["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("declining_balance_rate"));
            Assert.That(Texts(result, "assumptions"), Does.Contain("The rate follows from the residual value and the useful life. It is not rounded, while the function DB of spreadsheet programs rounds it to 3 decimal places."));
        }
    }

    [Test]
    public async Task AResidualValueWhichIsNotReachedIsNamed()
    {
        var never = await ResultOfAsync("""{"cost":10000,"residual_value":0,"useful_life":3,"method":"declining_balance","months_in_first_year":12,"rounding":"cents","outputs":[],"rate":"0.5"}""");
        var early = await ResultOfAsync("""{"cost":10000,"residual_value":4000,"useful_life":3,"method":"declining_balance","months_in_first_year":12,"rounding":"cents","outputs":[],"rate":"1/2"}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(never, "issues"), Is.EqualTo(new[] { "At the end, the book value is 1250 and not the residual value of 0, since a declining balance takes only a share of what is left." }));
            Assert.That(Texts(early, "issues"), Is.EqualTo(new[] { "The residual value is reached in year 2, so the years after it take nothing." }));
            Assert.That(Row(early, ^1), Is.EqualTo(new[] { "3", "4000", "0", "4000" }));
        }
    }

    [Test]
    public async Task TheUseOfEachYearHasItsOwnColumn()
    {
        var partOfTheLife = await ResultOfAsync("""{"cost":50000,"residual_value":5000,"useful_life":8,"method":"units_of_production","months_in_first_year":12,"rounding":"cents","outputs":[30000,45001],"total_output":200000}""");
        var tooMuch = await ResultOfAsync("""{"cost":50000,"residual_value":5000,"useful_life":2,"method":"units_of_production","months_in_first_year":12,"rounding":"cents","outputs":[150000,60000],"total_output":200000}""");
        var wholeLife = await ResultOfAsync("""{"cost":50000,"residual_value":5000,"useful_life":2,"method":"units_of_production","months_in_first_year":12,"rounding":"cents","outputs":[1,2]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(partOfTheLife["schedule"]!.AsObject(), "columns"), Is.EqualTo(new[] { "year", "output", "opening_book_value", "depreciation", "closing_book_value" }));
            Assert.That(Row(partOfTheLife, ^1), Is.EqualTo(new[] { "2", "45001", "43250", "10125.23", "33124.77" }));
            Assert.That(Texts(partOfTheLife, "issues"), Is.EqualTo(new[] { "After the years of 'outputs', the book value is 33124.77. The residual value of 5000 is reached once the total output is used up." }));
            Assert.That(Texts(tooMuch, "issues"), Is.EqualTo(new[] { "The values of 'outputs' add up to 210000, which is more than the total output of 200000. Nothing is taken beyond the residual value." }));
            Assert.That(Text(wholeLife, "total_output"), Is.EqualTo("3"));
            Assert.That(Text(wholeLife, "final_book_value"), Is.EqualTo("5000"));
            Assert.That(wholeLife["formula"]!["id"]!.GetValue<string>(), Is.EqualTo("units_of_production_depreciation"));
        }
    }

    [TestCase("\"cost\":0", "Argument 'cost' has to be above 0, but was 0.")]
    [TestCase("\"cost\":30000.005", "Argument 'cost' has the amount 30000.005, but with the rounding 'cents', an amount has at most 2 decimal places.")]
    [TestCase("\"cost\":null", "Missing required argument 'cost'.")]
    [TestCase("\"residual_value\":30000", "Argument 'residual_value' has to be at least 0 and below the 'cost' of 30000, but was 30000.")]
    [TestCase("\"residual_value\":-1", "Argument 'residual_value' has to be at least 0 and below the 'cost' of 30000, but was -1.")]
    [TestCase("\"useful_life\":0", "Argument 'useful_life' is a number of years from one month to 100 years, but was 0.")]
    [TestCase("\"useful_life\":120", "Argument 'useful_life' is a number of years from one month to 100 years, but was 120.")]
    [TestCase("\"useful_life\":8.3", "Argument 'useful_life' was 8.3 years, which are 99.6 months, but it has to be a whole number of months, such as 8.5 for 8 years and 6 months.")]
    [TestCase("\"method\":\"linear\"", "Argument 'method' must be one of straight_line, declining_balance, declining_balance_then_straight_line, units_of_production, but was \"linear\".")]
    [TestCase("\"months_in_first_year\":0", "Argument 'months_in_first_year' must be a whole number from 1 to 12, but was 0.")]
    [TestCase("\"months_in_first_year\":null", "Missing required argument 'months_in_first_year'.")]
    [TestCase("\"rate\":0.1", "Argument 'rate' is not used by the method 'straight_line'. Leave it out.")]
    [TestCase("\"total_output\":5", "Argument 'total_output' is not used by the method 'straight_line'. Leave it out.")]
    [TestCase("\"outputs\":[5]", "Argument 'outputs' is not used by the method 'straight_line'. It has to be an empty list.")]
    [TestCase("\"method\":\"declining_balance\",\"residual_value\":0", "Without 'rate', the method 'declining_balance' needs a 'residual_value' above 0, since the rate follows from it, and a declining balance never reaches 0.")]
    [TestCase("\"method\":\"declining_balance\",\"rate\":30", "Argument 'rate' was 30, i.e., 3000%. A rate is a fraction of at most 1, which is 100%: 3.5% is 0.035.")]
    [TestCase("\"method\":\"declining_balance\",\"rate\":0", "Argument 'rate' has to be above 0, but was 0.")]
    [TestCase("\"method\":\"declining_balance_then_straight_line\"", "Argument 'rate' is required for the method 'declining_balance_then_straight_line': it is the share of the book value which a full year takes before the change.")]
    [TestCase("\"method\":\"units_of_production\"", "Argument 'outputs' is an empty list, but the method 'units_of_production' needs how much the asset was used in each year.")]
    [TestCase("\"method\":\"units_of_production\",\"outputs\":[1],\"months_in_first_year\":6", "With the method 'units_of_production', argument 'months_in_first_year' has to be 12, but was 6. The first value of 'outputs' already says how much the first year takes.")]
    [TestCase("\"method\":\"units_of_production\",\"outputs\":[1,2,3],\"useful_life\":2", "Argument 'outputs' has 3 values, one for each year, which are more than the 'useful_life' has years.")]
    [TestCase("\"method\":\"units_of_production\",\"outputs\":[1,-2]", "Every value of argument 'outputs' has to be at least 0, but value 2 was -2.")]
    [TestCase("\"method\":\"units_of_production\",\"outputs\":[1],\"total_output\":0", "Argument 'total_output' has to be above 0, but was 0.")]
    [TestCase("\"method\":\"units_of_production\",\"outputs\":[0,0]", "Every value of argument 'outputs' is 0, and 'total_output' is missing, so nothing says how much the asset can be used.")]
    [TestCase("\"first_year\":1", "Argument 'first_year' must be a whole number from 1,900 to 2,200, but was 1. Leave it out when nobody named it.")]
    public async Task AnAssetWhoseNumbersDoNotFitIsRefused(string changedArguments, string expected)
    {
        var arguments = JsonNode.Parse($"{{{MACHINE}}}")!.AsObject();
        foreach (var (key, value) in JsonNode.Parse($"{{{changedArguments}}}")!.AsObject())
            arguments[key] = value?.DeepClone();

        Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(TOOL, arguments.ToJsonString(), Context()), Is.EqualTo(expected));
    }

    [Test]
    public void AFormulaForARateWhichTakesNothingIsRefused() => Assert.That(
        async () => await ResultOfAsync("""{"cost":10000,"residual_value":0,"useful_life":3,"method":"declining_balance","months_in_first_year":12,"rounding":"cents","outputs":[],"rate":"1/2 - 1/2"}"""),
        Throws.TypeOf<MathComputationException>().With.Message.EqualTo("Argument 'rate' has to be above 0, but was 0."));

    /// <summary>
    /// The longest schedule there is, without rounding, and with a rate which a formula names.
    /// </summary>
    [Test]
    public async Task TheLongestScheduleTakesNoTime()
    {
        var start = TimeProvider.System.GetTimestamp();
        await ResultOfAsync("""{"cost":1000000000000000,"residual_value":0.01,"useful_life":100,"method":"declining_balance_then_straight_line","months_in_first_year":1,"rounding":"none","outputs":[],"rate":"1/99.7"}""");

        Assert.That(TimeProvider.System.GetElapsedTime(start), Is.LessThan(TimeSpan.FromSeconds(4)), "A Raspberry Pi takes about five times as long, and the limit is 20 seconds.");
    }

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

    private static List<string> Row(JsonObject result, Index index) => [..result["schedule"]!["rows"]!.AsArray().ToList()[index]!.AsArray().Select(cell => cell!.GetValue<string>())];
}