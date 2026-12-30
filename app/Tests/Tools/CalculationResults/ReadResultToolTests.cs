using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks what read_result tells the model about a stored result, what it refuses, and when it offers itself.
/// </summary>
[TestFixture]
public sealed class ReadResultToolTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private FakeRuntime runtime = null!;

    private RustService rustService = null!;

    private TemporaryResultPlace place = null!;

    private ReadResultTool tool = null!;

    [SetUp]
    public void Prepare()
    {
        this.runtime = new(SUSPICIOUS_PASSAGE);
        this.rustService = new(this.runtime);
        this.place = new();
        this.tool = new(new(this.rustService, new(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance));
    }

    [TearDown]
    public void CleanUp()
    {
        this.place.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task AVectorComesWithItsOriginAndAllDigits()
    {
        await this.place.AddAsync(new("call-1", "linear_algebra", "normalize", "result", CalculationResultKind.VECTOR, 2, 1, 15, "not a = 0", SymbolicVerification.PASSED, [Row("sqrt(2)", "1.41421356237310"), Row("1/3", "0.333333333333333")]));

        var answer = await this.ReadAsync("r1", "all");

        Assert.That(answer.ToJsonString(), Is.EqualTo("""{"id":"r1","kind":"vector","entry_count":2,"name":"result","computed_by":"linear_algebra","operation":"normalize","condition":"not a = 0","verification":"passed","digits":15,"entries":[{"entry":1,"exact":"sqrt(2)","decimal":"1.41421356237310"},{"entry":2,"exact":"1/3","decimal":"0.333333333333333"}],"has_more":false}"""));
    }

    [Test]
    public async Task AMatrixComesWithRowsAndColumns()
    {
        await this.AddMatrixAsync();

        var answer = await this.ReadAsync("r1", "all", from: 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer["row_count"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(answer["column_count"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(answer.ContainsKey("entry_count"), Is.False);
            Assert.That(answer["entries"]!.ToJsonString(), Is.EqualTo("""[{"row":1,"column":3,"exact":"3","decimal":"3"},{"row":2,"column":1,"exact":"-4","decimal":"-4"},{"row":2,"column":2,"exact":"5","decimal":"5"},{"row":2,"column":3,"exact":"6","decimal":"6"}]"""));
        }
    }

    [Test]
    public async Task ATableComesWithItsColumnsAndWholeRows()
    {
        await this.AddTableAsync();

        var answer = await this.ReadAsync("r1", "all");

        Assert.That(answer.ToJsonString(), Is.EqualTo("""{"id":"r1","kind":"table","row_count":5,"column_count":4,"name":"schedule","computed_by":"finance","operation":"amortize","verification":"passed","columns":[{"column":1,"name":"Due","type":"date"},{"column":2,"name":"Balance","type":"number"},{"column":3,"name":"Note","type":"text"},{"column":4,"name":"Note","type":"text"}],"rows":[{"row":1,"cells":["2027-01-31","900.5","first",null]},{"row":2,"cells":["2027-02-28","1000",null,"extra"]},{"row":3,"cells":["2027-03-31",null,"pause",null]},{"row":4,"cells":["2027-04-30","-5","last rate",null]},{"row":5,"cells":["2027-05-31","1e3",null,null]}],"has_more":false}"""));
    }

    [Test]
    public async Task ASingleRowOrColumnOfATableIsRead()
    {
        await this.AddTableAsync();

        var row = await this.ReadAsync("r1", "row", "4");
        var byName = await this.ReadAsync("r1", "column", "Balance", from: 2);
        var byNumber = await this.ReadAsync("r1", "column", "2", from: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(row["rows"]!.ToJsonString(), Is.EqualTo("""[{"row":4,"cells":["2027-04-30","-5","last rate",null]}]"""));
            Assert.That(row["columns"]!.AsArray(), Has.Count.EqualTo(4));
            Assert.That(byName["columns"]!.ToJsonString(), Is.EqualTo("""[{"column":2,"name":"Balance","type":"number"}]"""));
            Assert.That(byName["rows"]!.ToJsonString(), Is.EqualTo("""[{"row":2,"cells":["1000"]},{"row":3,"cells":[null]},{"row":4,"cells":["-5"]},{"row":5,"cells":["1e3"]}]"""));
            Assert.That(byNumber.ToJsonString(), Is.EqualTo(byName.ToJsonString()));
        }
    }

    [Test]
    public async Task RowsOfATableAreFoundByASingleColumn()
    {
        await this.AddTableAsync();

        var greater = await this.ReadAsync("r1", "greater_than", "900", column: "Balance");
        var less = await this.ReadAsync("r1", "less_than", "0", column: "2");
        var largest = await this.ReadAsync("r1", "largest", column: "Balance");
        var smallest = await this.ReadAsync("r1", "smallest", column: "Balance", from: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rows(greater), Is.EqualTo(new[] { 1, 2, 5 }));
            Assert.That(greater["match_count"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(greater["issues"]!.ToJsonString(), Is.EqualTo("""["1 row has no number in this column, and was not compared."]"""));
            Assert.That(greater["rows"]![0]!["cells"]!.AsArray(), Has.Count.EqualTo(4), "The other cells of the row tell what the number belongs to.");
            Assert.That(Rows(less), Is.EqualTo(new[] { 4 }));
            Assert.That(Rows(largest), Is.EqualTo(new[] { 2, 5, 1, 4 }), "The first of two equal numbers goes first.");
            Assert.That(Rows(smallest), Is.EqualTo(new[] { 4, 2, 5 }));
        }
    }

    [Test]
    public async Task ATextIsFoundInAnyColumnOfATableOrInASingleOne()
    {
        await this.AddTableAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rows(await this.ReadAsync("r1", "text", "a")), Is.EqualTo(new[] { 2, 3, 4 }));
            Assert.That(Rows(await this.ReadAsync("r1", "text", "a", column: "3")), Is.EqualTo(new[] { 3, 4 }));
            Assert.That(Rows(await this.ReadAsync("r1", "text", "lastrate")), Is.EqualTo(new[] { 4 }));
            Assert.That(Rows(await this.ReadAsync("r1", "text", "2027-05")), Is.EqualTo(new[] { 5 }));
        }
    }

    [TestCase("all", "", null)]
    [TestCase("column", "Text", null)]
    [TestCase("text", "x", null)]
    [TestCase("text", "x", "Text")]
    [TestCase("greater_than", "0", "Number")]
    public async Task ALongTableComesInPagesWithoutGapsOrRepeats(string find, string value, string? column)
    {
        const int ROW_COUNT = 90;
        await this.place.AddAsync(NewTable([new("Number", TableColumnType.NUMBER), new("Text", TableColumnType.TEXT)], ROW_COUNT, Enumerable.Range(1, ROW_COUNT).Select(number => new[] { Text(number), new('x', 900) })));

        List<int> read = [];
        List<int> lengths = [];
        var arguments = Arguments("r1", find, value, 1, column);
        JsonObject answer;
        do
        {
            answer = await this.RunAsync(arguments);
            lengths.Add(answer.ToJsonString().Length);
            read.AddRange(Rows(answer));
            arguments = answer["next"]?.DeepClone().AsObject() ?? [];
        }
        while (answer["has_more"]!.GetValue<bool>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read, Is.EqualTo(Enumerable.Range(1, ROW_COUNT)));
            Assert.That(lengths, Has.Count.EqualTo(5).And.All.LessThan(20_600));
        }
    }

    [Test]
    public async Task ATableWhichWasShortenedSaysSo()
    {
        await this.AddTableAsync();
        var text = await File.ReadAllTextAsync(this.place.PathOf("r1"));
        await File.WriteAllTextAsync(this.place.PathOf("r1"), text.Replace("\"verification\"", "\"fullRowCount\": 2000000,\n  \"verification\"", StringComparison.Ordinal));

        Assert.That((await this.ReadAsync("r1", "row", "1"))["issues"]!.ToJsonString(), Is.EqualTo("""["The table had 2000000 rows when it was computed, and only the first 5 of them were stored."]"""));
    }

    [Test]
    public async Task TextForTheModelInATableIsRemoved()
    {
        await this.place.AddAsync(NewTable([new($"Name {SUSPICIOUS_PASSAGE}", TableColumnType.TEXT), new("Number", TableColumnType.NUMBER)], 1, [[$"cell {SUSPICIOUS_PASSAGE}", "1"]]));

        var answer = await this.ReadAsync("r1", "all");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(answer["columns"]![0]!["name"]!.GetValue<string>(), Is.EqualTo($"Name {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(answer["rows"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["row"] = 1, ["cells"] = new JsonArray($"cell {FakeRuntime.REDACTION_MARKER}", "1") }).ToJsonString()));
        }
    }

    [TestCase("all", "", 1, null, "The AI wants to read the rows of the stored result '[r1]'.")]
    [TestCase("all", "", 5, null, "The AI wants to read the rows of the stored result '[r1]'. The AI wants to begin with row [5].")]
    [TestCase("row", "2", 1, null, "The AI wants to read row [2] of the stored result '[r1]'.")]
    [TestCase("column", "Balance", 1, null, "The AI wants to read column [Balance] of the stored result '[r1]'.")]
    [TestCase("text", "rate", 1, null, "The AI wants to find the rows of the stored result '[r1]' which contain '[rate]'.")]
    [TestCase("text", "rate", 1, "3", "The AI wants to find the rows of the stored result '[r1]' which contain '[rate]' in the column '[3]'.")]
    [TestCase("greater_than", "2.5", 1, "Balance", "The AI wants to find the rows of the stored result '[r1]' with a number greater than '[2.5]' in the column '[Balance]'.")]
    [TestCase("less_than", "2.5", 1, "Balance", "The AI wants to find the rows of the stored result '[r1]' with a number less than '[2.5]' in the column '[Balance]'.")]
    [TestCase("largest", "", 1, "Balance", "The AI wants to find the rows of the stored result '[r1]' with the largest numbers in the column '[Balance]'.")]
    [TestCase("smallest", "", 1, "Balance", "The AI wants to find the rows of the stored result '[r1]' with the smallest numbers in the column '[Balance]'.")]
    public async Task TheConfirmationSaysWhichRowsTheAIWants(string find, string value, int from, string? column, string expected)
    {
        await this.AddTableAsync();

        var description = await this.tool.DescribeCallAsync(DescribedToolCall.Arguments(Arguments("r1", find, value, from, column).ToJsonString()), this.Context());

        Assert.That(DescribedToolCall.Show(description), Is.EqualTo(expected));
    }

    [TestCase("all", "", 6, null, "Argument 'from' is 6, but the stored result r1 (table with 5 rows and 4 columns) has 5 rows only.")]
    [TestCase("all", "", 1, "Balance", "Argument 'column' is 'Balance', but 'find' is 'all', which does not use it.")]
    [TestCase("column", "", 1, null, "Argument 'value' must be the number or the name of a column when 'find' is 'column', but was ''.")]
    [TestCase("column", "balance", 1, null, "Argument 'value' is 'balance', but no column of the stored result r1 (table with 5 rows and 4 columns) has exactly this name.")]
    [TestCase("column", "2027", 1, null, "Argument 'value' is '2027', which counts as a number, but the columns of the stored result r1 (table with 5 rows and 4 columns) have the numbers 1 to 4.")]
    [TestCase("column", "0", 1, null, "Argument 'value' is '0', which counts as a number, but the columns of the stored result r1 (table with 5 rows and 4 columns) have the numbers 1 to 4.")]
    [TestCase("text", "rate", 1, "Note", "Argument 'column' is 'Note', but several columns of the stored result r1 (table with 5 rows and 4 columns) have this name, those with the numbers 3, 4.")]
    [TestCase("largest", "", 1, null, "Argument 'column' is missing, but 'find' is 'largest', which compares the numbers of a single column of the stored result r1 (table with 5 rows and 4 columns).")]
    [TestCase("greater_than", "1", 1, "Due", "Argument 'column' is 'Due', but this column of the stored result r1 (table with 5 rows and 4 columns) holds no numbers to compare.")]
    public async Task ACallWhichDoesNotFitATableIsRefusedBeforehand(string find, string value, int from, string? column, string expected)
    {
        await this.AddTableAsync();

        Assert.That(await this.RefusalAsync("r1", find, value, from, column), Is.EqualTo(expected));
    }

    [Test]
    public async Task OnlyATableHasNamedColumns()
    {
        await this.AddMatrixAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("r1", "largest", string.Empty, 1, "2"), Is.EqualTo("Argument 'column' is '2', but the stored result r1 (2 x 3 matrix) is no table."));
            Assert.That(await this.RefusalAsync("r1", "column", "Balance", 1), Is.EqualTo("Argument 'value' must be the number of a column, counted from 1, when 'find' is 'column', but was 'Balance'."));
        }
    }

    /// <summary>
    /// The columns of a stored matrix are its eigenvectors, for example.
    /// </summary>
    [Test]
    public async Task ASingleRowOrColumnIsRead()
    {
        await this.AddMatrixAsync();
        await this.place.AddAsync(NewVector(15, Row("7", "7"), Row("8", "8")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.ReadAsync("r1", "row", "2"))["entries"]!.ToJsonString(), Is.EqualTo("""[{"row":2,"column":1,"exact":"-4","decimal":"-4"},{"row":2,"column":2,"exact":"5","decimal":"5"},{"row":2,"column":3,"exact":"6","decimal":"6"}]"""));
            Assert.That((await this.ReadAsync("r1", "column", "3"))["entries"]!.ToJsonString(), Is.EqualTo("""[{"row":1,"column":3,"exact":"3","decimal":"3"},{"row":2,"column":3,"exact":"6","decimal":"6"}]"""));
            Assert.That((await this.ReadAsync("r1", "column", "3")).ContainsKey("match_count"), Is.False);
            Assert.That(ExactEntries(await this.ReadAsync("r2", "row", "2")), Is.EqualTo(new[] { "8" }), "A vector is a matrix with a single column.");
            Assert.That(ExactEntries(await this.ReadAsync("r2", "column", "1")), Is.EqualTo(new[] { "7", "8" }));
        }
    }

    [Test]
    public async Task ALongRowOrColumnComesInPages()
    {
        const int SIZE = 50;
        await this.place.AddAsync(new("call-1", "linear_algebra", "inverse", "result", CalculationResultKind.MATRIX, SIZE, SIZE, null, null, SymbolicVerification.PROVED, Enumerable.Range(1, SIZE).Select(row => new CalculationResultRow { Exact = [..Enumerable.Range(1, SIZE).Select(column => $"{new string('1', 900)}{Text(row * 100 + column)}")] })));

        foreach (var find in new[] { "row", "column" })
        {
            List<string> read = [];
            var arguments = Arguments("r1", find, "3", 1);
            JsonObject answer;
            do
            {
                answer = await this.RunAsync(arguments);
                read.AddRange(ExactEntries(answer).Select(entry => entry[900..]));
                arguments = answer["next"]?.DeepClone().AsObject() ?? [];
            }
            while (answer["has_more"]!.GetValue<bool>());

            Assert.That(read, Is.EqualTo(Enumerable.Range(1, SIZE).Select(number => Text(find is "row" ? 300 + number : number * 100 + 3))));
        }
    }

    [Test]
    public async Task AMissingValueIsNullAndAMissingFormIsLeftOut()
    {
        await this.place.AddAsync(new("call-1", "linear_algebra", "scale_vector", "result", CalculationResultKind.VECTOR, 2, 1, 15, null, SymbolicVerification.PASSED, [new() { Decimals = ["1.5"] }, new() { Decimals = [null] }]));

        var answer = await this.ReadAsync("r1", "all");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer["entries"]!.ToJsonString(), Is.EqualTo("""[{"entry":1,"decimal":"1.5"},{"entry":2,"decimal":null}]"""));
            Assert.That(answer.ContainsKey("condition"), Is.False);
        }
    }

    [Test]
    public async Task ATextIsFoundWhateverItsSpaces()
    {
        await this.place.AddAsync(NewVector(null, Row("2 * sqrt(2)", "2.8284"), Row("X", null), Row("7/2", "3.5"), Row("x + 1", null)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Positions(await this.ReadAsync("r1", "text", "2*sqrt( 2 )")), Is.EqualTo(new[] { 1 }));
            Assert.That(Positions(await this.ReadAsync("r1", "text", "x")), Is.EqualTo(new[] { 4 }), "X is another variable.");
            Assert.That(Positions(await this.ReadAsync("r1", "text", "3.5")), Is.EqualTo(new[] { 3 }), "A decimal counts as well.");
            Assert.That((await this.ReadAsync("r1", "text", "y"))["match_count"]!.GetValue<int>(), Is.Zero);
        }
    }

    [Test]
    public async Task NumbersAreComparedByTheirValue()
    {
        await this.place.AddAsync(NewVector(15, Row("10", "10"), Row("9", "9"), Row("10^30", "1e+30"), Row("-20", "-20"), Row("x", null), Row("2 + i", "2 + i"), Row("10^(-30)", "1e-30"), Row("9", "9")));

        var greater = await this.ReadAsync("r1", "greater_than", "9.0");
        var less = await this.ReadAsync("r1", "less_than", "1e-3");
        var largest = await this.ReadAsync("r1", "largest");
        var smallest = await this.ReadAsync("r1", "smallest", from: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Positions(greater), Is.EqualTo(new[] { 1, 3 }), "As texts, 9 would be greater than 10.");
            Assert.That(greater["match_count"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(greater["issues"]!.ToJsonString(), Is.EqualTo("""["2 entries have no real decimal, e.g., because of a variable, and were not compared."]"""));
            Assert.That(Positions(less), Is.EqualTo(new[] { 4, 7 }));
            Assert.That(Positions(largest), Is.EqualTo(new[] { 3, 1, 2, 8, 7, 4 }), "The first of two equal entries goes first.");
            Assert.That(largest.ContainsKey("match_count"), Is.False);
            Assert.That(Positions(smallest), Is.EqualTo(new[] { 4, 7, 2, 8, 3 }), "The entries before the one to begin with are left out.");
        }
    }

    [Test]
    public async Task OnlyTheTenOutermostEntriesAreReturned()
    {
        await this.place.AddAsync(NewVector(15, [..Enumerable.Range(1, 40).Select(number => Row(Text(number * 7 % 41), Text(number * 7 % 41)))]));

        var largest = await this.ReadAsync("r1", "largest");
        var smallest = await this.ReadAsync("r1", "smallest");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExactEntries(largest), Is.EqualTo(Enumerable.Range(0, 10).Select(offset => Text(40 - offset))));
            Assert.That(ExactEntries(smallest), Is.EqualTo(Enumerable.Range(1, 10).Select(Text)));
            Assert.That(largest["has_more"]!.GetValue<bool>(), Is.False);
        }
    }

    [TestCase("all", "")]
    [TestCase("text", "1")]
    [TestCase("greater_than", "0")]
    public async Task ALongResultComesInPagesWithoutGapsOrRepeats(string find, string value)
    {
        string[] entries = [..Enumerable.Range(1, 90).Select(number => $"{new string('1', 900)}{Text(number)}")];
        await this.place.AddAsync(NewVector(15, [..entries.Select(entry => Row(entry, "1"))]));

        List<string> read = [];
        List<int> lengths = [];
        var arguments = Arguments("r1", find, value, 1);
        JsonObject answer;
        do
        {
            answer = await this.RunAsync(arguments);
            lengths.Add(answer.ToJsonString().Length);
            read.AddRange(ExactEntries(answer));
            arguments = answer["next"]?.DeepClone().AsObject() ?? [];
        }
        while (answer["has_more"]!.GetValue<bool>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read, Is.EqualTo(entries));
            Assert.That(lengths, Has.Count.EqualTo(5).And.All.LessThan(20_500));
            Assert.That(answer.ContainsKey("next"), Is.False);
        }
    }

    /// <summary>
    /// The file of a large matrix has a hundred megabytes, which nobody should read for its first entries.
    /// </summary>
    [Test]
    public async Task NothingIsReadBehindTheRowOfAFullPage()
    {
        await this.place.AddAsync(NewVector(15, [..Enumerable.Range(1, 90).Select(_ => Row(new('1', 900), "1"))]));
        var lines = await File.ReadAllLinesAsync(this.place.PathOf("r1"));
        lines[^3] = "    no JSON";
        await File.WriteAllLinesAsync(this.place.PathOf("r1"), lines);

        var answer = await this.ReadAsync("r1", "all");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer["next"]!["from"]!.GetValue<int>(), Is.EqualTo(Positions(answer).Last() + 1));
            Assert.That(ExactEntries(await this.ReadAsync("r1", "row", "3")), Has.Exactly(1).Items);
            Assert.That(() => this.ReadAsync("r1", "largest"), Throws.ArgumentException.With.Message.Contains("damaged"), "The largest entry may be the last one.");
        }
    }

    [TestCase("all", "")]
    [TestCase("column", "1")]
    [TestCase("row", "80")]
    public async Task NothingIsReadBeforeTheRowToBeginWith(string find, string value)
    {
        await this.place.AddAsync(NewVector(15, [..Enumerable.Range(1, 90).Select(number => Row(Text(number), "1"))]));
        var lines = await File.ReadAllLinesAsync(this.place.PathOf("r1"));
        lines[^70] = "    no JSON";
        await File.WriteAllLinesAsync(this.place.PathOf("r1"), lines);

        var answer = await this.ReadAsync("r1", find, value, from: 80);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExactEntries(answer), Is.EqualTo(find is "row" ? ["80"] : Enumerable.Range(80, 11).Select(Text)));
            Assert.That(Positions(answer).First(), Is.EqualTo(80));
        }
    }

    [Test]
    public async Task ASingleLongEntryIsStillReturned()
    {
        var longest = new string('1', CalculationResultLimits.MAX_TEXT_LENGTH);
        await this.place.AddAsync(NewVector(15, Row(longest, "1"), Row(longest, "2"), Row("3", "3")));

        var all = await this.ReadAsync("r1", "all");
        var smallest = await this.ReadAsync("r1", "smallest");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Positions(all), Is.EqualTo(new[] { 1 }));
            Assert.That(all["next"]!.ToJsonString(), Is.EqualTo("""{"id":"r1","find":"all","value":"","from":2}"""));
            Assert.That(Positions(smallest), Is.EqualTo(new[] { 1 }));
            Assert.That(smallest["issues"]!.ToJsonString(), Is.EqualTo("""["The answer holds 1 of these entries only, since they are very long."]"""));
        }
    }

    /// <summary>
    /// A chat which somebody imports may bring files along in which a stranger wrote for the model.
    /// </summary>
    [Test]
    public async Task TextForTheModelInAFileIsRemoved()
    {
        await this.place.AddAsync(new("call-1", $"tool {SUSPICIOUS_PASSAGE}", $"operation {SUSPICIOUS_PASSAGE}", $"name {SUSPICIOUS_PASSAGE}", CalculationResultKind.VECTOR, 2, 1, 15, $"condition {SUSPICIOUS_PASSAGE}", SymbolicVerification.PROVED, [Row("1", $"decimal {SUSPICIOUS_PASSAGE}"), Row($"exact {SUSPICIOUS_PASSAGE}", "-2.5e-3")]));

        var answer = await this.ReadAsync("r1", "all");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(answer["name"]!.GetValue<string>(), Is.EqualTo($"name {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(answer["computed_by"]!.GetValue<string>(), Is.EqualTo($"tool {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(answer["operation"]!.GetValue<string>(), Is.EqualTo($"operation {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(answer["condition"]!.GetValue<string>(), Is.EqualTo($"condition {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(answer["entries"]![0]!["exact"]!.GetValue<string>(), Is.EqualTo("1"));
            Assert.That(answer["entries"]![0]!["decimal"]!.GetValue<string>(), Is.EqualTo($"decimal {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(answer["entries"]![1]!["exact"]!.GetValue<string>(), Is.EqualTo($"exact {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(answer["entries"]![1]!["decimal"]!.GetValue<string>(), Is.EqualTo("-2.5e-3"));
        }
    }

    [TestCase("r1", "all", "", 1, "The AI wants to read the entries of the stored result '[r1]'.")]
    [TestCase("r1", "all", "", 5, "The AI wants to read the entries of the stored result '[r1]'. The AI wants to begin with entry [5].")]
    [TestCase("r1", "row", "2", 1, "The AI wants to read row [2] of the stored result '[r1]'.")]
    [TestCase("r1", "column", "3", 1, "The AI wants to read column [3] of the stored result '[r1]'.")]
    [TestCase("r1", "text", "sqrt(2)", 1, "The AI wants to find the entries of the stored result '[r1]' which contain '[sqrt(2)]'.")]
    [TestCase("r1", "greater_than", "2.5", 1, "The AI wants to find the entries of the stored result '[r1]' which are greater than '[2.5]'.")]
    [TestCase("r1", "less_than", "-1e-3", 1, "The AI wants to find the entries of the stored result '[r1]' which are less than '[-1e-3]'.")]
    [TestCase("r1", "largest", "", 1, "The AI wants to find the largest entries of the stored result '[r1]'.")]
    [TestCase("r1", "smallest", "", 1, "The AI wants to find the smallest entries of the stored result '[r1]'.")]
    public async Task TheConfirmationSaysWhichEntriesTheAIWants(string id, string find, string value, int from, string expected)
    {
        await this.AddMatrixAsync();

        var description = await this.tool.DescribeCallAsync(DescribedToolCall.Arguments(Arguments(id, find, value, from).ToJsonString()), this.Context());

        Assert.That(DescribedToolCall.Show(description), Is.EqualTo(expected));
    }

    [TestCase("r7", "all", "", 1, "Argument 'id' is 'r7', the ID of a stored result which does not exist. The stored results of this conversation: r1 (2 x 3 matrix).")]
    [TestCase("../r1", "all", "", 1, "Argument 'id' must be the ID of a stored result, such as r1, but was '../r1'. The stored results of this conversation: r1 (2 x 3 matrix).")]
    [TestCase("r1", "all", "", 7, "Argument 'from' is 7, but the stored result r1 (2 x 3 matrix) has 6 entries only.")]
    [TestCase("r1", "all", "2", 1, "Argument 'value' must be an empty string when 'find' is 'all', but was '2'.")]
    [TestCase("r1", "largest", "2", 1, "Argument 'value' must be an empty string when 'find' is 'largest', but was '2'.")]
    [TestCase("r1", "row", "3", 1, "Argument 'value' is 3, but the stored result r1 (2 x 3 matrix) has 2 rows only.")]
    [TestCase("r1", "column", "4", 1, "Argument 'value' is 4, but the stored result r1 (2 x 3 matrix) has 3 columns only.")]
    [TestCase("r1", "row", "0", 1, "Argument 'value' must be the number of a row, counted from 1, when 'find' is 'row', but was '0'.")]
    [TestCase("r1", "column", "", 1, "Argument 'value' must be the number of a column, counted from 1, when 'find' is 'column', but was ''.")]
    [TestCase("r1", "column", "1.0", 1, "Argument 'value' must be the number of a column, counted from 1, when 'find' is 'column', but was '1.0'.")]
    [TestCase("r1", "text", " ", 1, "Argument 'value' is empty, but 'find' is 'text', which looks for that text.")]
    [TestCase("r1", "greater_than", "1/3", 1, "Argument 'value' must be a decimal number, such as 2.5 or -1e-3, when 'find' is 'greater_than', but was '1/3'.")]
    [TestCase("r1", "less_than", "", 1, "Argument 'value' must be a decimal number, such as 2.5 or -1e-3, when 'find' is 'less_than', but was ''.")]
    public async Task ACallWhichDoesNotFitIsRefusedBeforehand(string id, string find, string value, int from, string expected)
    {
        await this.AddMatrixAsync();

        Assert.That(await this.RefusalAsync(id, find, value, from), Is.EqualTo(expected));
    }

    [Test]
    public async Task ATooLongValueIsRefused()
    {
        await this.AddMatrixAsync();

        Assert.That(await this.RefusalAsync("r1", "text", new('1', 201), 1), Is.EqualTo("Argument 'value' has 201 characters, but at most 200 are read."));
    }

    [Test]
    public async Task AFileWhichIsGoneIsRefusedBeforehand()
    {
        await this.AddMatrixAsync();
        File.Delete(this.place.PathOf("r1"));

        Assert.That(await this.RefusalAsync("r1", "all", string.Empty, 1), Is.EqualTo("The stored result r1 (2 x 3 matrix) is no longer available, since its file is missing. The stored results of this conversation: r1 (2 x 3 matrix)."));
    }

    /// <summary>
    /// What this version knows of the size says nothing about such a result, so not even a wrong entry to begin with comes first.
    /// </summary>
    [TestCase(1)]
    [TestCase(100)]
    public async Task AResultOfAnUnknownKindIsRefusedAsOneOfANewerVersion(int from)
    {
        await this.AddMatrixAsync();
        this.place.Results[0] = this.place.Results[0] with { KindName = "HOLOGRAM" };

        Assert.That(await this.RefusalAsync("r1", "all", string.Empty, from), Is.EqualTo("The stored result r1 comes from a newer version of AI Studio, whose files this version cannot read. The stored results of this conversation: r1."));
    }

    [Test]
    public async Task AFileOfAnUnknownKindIsRefusedAsOneOfANewerVersion()
    {
        await this.AddMatrixAsync();
        await File.WriteAllTextAsync(this.place.PathOf("r1"), (await File.ReadAllTextAsync(this.place.PathOf("r1"))).Replace("\"kind\": \"matrix\"", "\"kind\": \"hologram\"", StringComparison.Ordinal));

        Assert.That(await this.RefusalAsync("r1", "all", string.Empty, 1), Does.StartWith("The stored result r1 (2 x 3 matrix) comes from a newer version of AI Studio, whose files this version cannot read. "));
    }

    [Test]
    public async Task ADamagedRowIsRefusedInTheRun()
    {
        await this.AddMatrixAsync();
        await File.WriteAllTextAsync(this.place.PathOf("r1"), (await File.ReadAllTextAsync(this.place.PathOf("r1"))).Replace("\"6\"", "6", StringComparison.Ordinal));

        var refusal = await Assert.ThrowsAsync<ArgumentException>(async () => await this.ReadAsync("r1", "all"));

        Assert.That(refusal!.Message, Does.StartWith("The stored result r1 (2 x 3 matrix) cannot be read, since its file is damaged. "));
    }

    [Test]
    public async Task WithoutAStoreThereAreNoResults()
    {
        var refusal = await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, Arguments("r1", "all", string.Empty, 1).ToJsonString(), DescribedToolCall.Context());

        Assert.That(refusal, Is.EqualTo("Argument 'id' is 'r1', the ID of a stored result which does not exist. This conversation has no stored results."));
    }

    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, true, true)]
    [TestCase(false, false, false)]
    public async Task TheToolIsOfferedNextToOneWhichStoresResultsOrOnceThereIsAResult(bool offersLinearAlgebra, bool hasResult, bool isOffered)
    {
        var chat = new ChatThread();
        if (hasResult)
            chat.KeptCalculationResults.Add(new() { Id = "r1", Kind = CalculationResultKind.VECTOR, RowCount = 40, ColumnCount = 1 });

        var definition = this.tool.GetDefinition();
        var function = await this.tool.ResolveFunctionAsync(definition, new()
        {
            Provider = AIStudio.Settings.Provider.NONE,
            Component = AIStudio.Tools.Components.CHAT,
            ProviderConfidence = ConfidenceLevel.HIGH,
            ChatThread = chat,
            CandidateToolIds = new HashSet<string>(StringComparer.Ordinal) { offersLinearAlgebra ? ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID : ToolSelectionRules.CALCULATE_TOOL_ID },
        });

        Assert.That(function, isOffered ? Is.SameAs(definition.Function) : Is.Null, "The function never names the results, so that the prompt cache of a provider keeps working.");
    }

    private static CalculationResultRow Row(string exact, string? decimalText) => new() { Exact = [exact], Decimals = [decimalText] };

    private static NewCalculationResult NewVector(int? digits, params CalculationResultRow[] rows) => new("call-1", "linear_algebra", "scale_vector", "result", CalculationResultKind.VECTOR, rows.Length, 1, digits, null, SymbolicVerification.PROVED, rows);

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static JsonObject Arguments(string id, string find, string value, int from, string? column = null)
    {
        var arguments = new JsonObject
        {
            ["id"] = id,
            ["find"] = find,
            ["value"] = value,
            ["from"] = from,
        };

        if (column is not null)
            arguments["column"] = column;

        return arguments;
    }

    private static IEnumerable<int> Rows(JsonObject answer) => answer["rows"]!.AsArray().Select(row => row!["row"]!.GetValue<int>());

    private static NewCalculationResult NewTable(IReadOnlyList<TableColumn> columns, int rowCount, IEnumerable<IReadOnlyList<string?>> rows) => NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", columns, rowCount, SymbolicVerification.PASSED, rows);

    private static IEnumerable<int> Positions(JsonObject answer) => answer["entries"]!.AsArray().Select(entry => entry!["entry"]!.GetValue<int>());

    private static IEnumerable<string> ExactEntries(JsonObject answer) => answer["entries"]!.AsArray().Select(entry => entry!["exact"]!.GetValue<string>());

    private Task AddMatrixAsync() => this.place.AddAsync(new("call-1", "linear_algebra", "invert", "result", CalculationResultKind.MATRIX, 2, 3, 15, null, SymbolicVerification.PROVED, [new() { Exact = ["1", "2", "3"], Decimals = ["1", "2", "3"] }, new() { Exact = ["-4", "5", "6"], Decimals = ["-4", "5", "6"] }]));

    private Task AddTableAsync() => this.place.AddAsync(NewTable([new("Due", TableColumnType.DATE), new("Balance", TableColumnType.NUMBER), new("Note", TableColumnType.TEXT), new("Note", TableColumnType.TEXT)], 5,
    [
        ["2027-01-31", "900.5", "first", null],
        ["2027-02-28", "1000", null, "extra"],
        ["2027-03-31", null, "pause", null],
        ["2027-04-30", "-5", "last rate", null],
        ["2027-05-31", "1e3", null, null],
    ]));

    private ToolCallDescriptionContext Context() => DescribedToolCall.Context(calculationResults: this.place.Store);

    private Task<string> RefusalAsync(string id, string find, string value, int from, string? column = null) => DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, Arguments(id, find, value, from, column).ToJsonString(), this.Context());

    private Task<JsonObject> ReadAsync(string id, string find, string value = "", int from = 1, string? column = null) => this.RunAsync(Arguments(id, find, value, from, column));

    private async Task<JsonObject> RunAsync(JsonObject arguments)
    {
        var result = await this.tool.ExecuteAsync(DescribedToolCall.Arguments(arguments.ToJsonString()), new()
        {
            Definition = this.tool.GetDefinition(),
            ChatThread = new ChatThread(),
            Provider = new NoProvider(),
            SettingsManager = new(NullLogger<SettingsManager>.Instance, this.rustService),
            SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
            CalculationResults = this.place.Store,
        });

        return (JsonObject)result.JsonContent!;
    }
}