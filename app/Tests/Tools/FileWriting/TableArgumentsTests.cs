using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks how a table of a model is read: what it holds afterward, and what the model learns about a wrong one.
/// </summary>
[TestFixture]
public sealed class TableArgumentsTests
{
    private const string COLUMNS = """[{"name":" Artikel ","type":"text"},{"name":"Preis €","type":"number"},{"name":"Datum 日本","type":"date"},{"name":"","type":"boolean"}]""";

    [Test]
    public void ATableHoldsItsColumnsAndTheCheckedCells()
    {
        var table = Read(COLUMNS, """[{"cells":["007"," +3.50 ","2026-12-25","TRUE"]},{"cells":[" Größe\nM ","","",""]}]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.Columns, Is.EqualTo(new TableColumn[] { new("Artikel", TableColumnType.TEXT), new("Preis €", TableColumnType.NUMBER), new("Datum 日本", TableColumnType.DATE), new(string.Empty, TableColumnType.BOOLEAN) }));
            Assert.That(table.Rows, Has.Count.EqualTo(2));
            Assert.That(table.Rows[0], Is.EqualTo(new[] { "007", "3.50", "2026-12-25", "true" }));
            Assert.That(table.Rows[1], Is.EqualTo(new[] { " Größe\nM ", string.Empty, string.Empty, string.Empty }));
        }
    }

    [Test]
    public void ATableMayHaveNoRowsAndColumnsOfTheSameName()
    {
        var table = Read("""[{"name":"Wert","type":"number"},{"name":"Wert","type":"number"}]""", "[]");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.Columns.Select(column => column.Name), Is.EqualTo(new[] { "Wert", "Wert" }));
            Assert.That(table.Rows, Is.Empty);
        }
    }

    [TestCase("[]", "is empty")]
    [TestCase("null", "Missing required argument 'columns'")]
    [TestCase("\"Artikel\"", "must be a list of objects")]
    [TestCase("""["Artikel"]""", "'name'")]
    [TestCase("""[{"name":"Artikel","type":"text"},{"name":"Preis"}]""", "value 2 was")]
    [TestCase("""[{"name":"Preis","type":"currency"}]""", "text, number, date, or boolean")]
    [TestCase("""[{"name":5,"type":"text"}]""", "the string 'name'")]
    [TestCase("""[{"name":"Artikel\nnummer","type":"text"}]""", "column 1 was named 'Artikel nummer'")]
    [TestCase("""[{"name":"","type":"text"},{"name":" ","type":"text"}]""", "no header")]
    public void WrongColumnsAreRefused(string columns, string expectedText) => Assert.That(Refusal(columns, "[]"), Does.Contain(expectedText));

    [TestCase("null", "Missing required argument 'rows'")]
    [TestCase("""[["a","1","",""]]""", "the list 'cells'")]
    [TestCase("""[{"cells":["a","1","",""]},{"values":["b"]}]""", "value 2 was")]
    [TestCase("""[{"cells":["a",12.5,"",""]}]""", "cell 2 of row 1 was 12.5")]
    [TestCase("""[{"cells":["a","1","",null]}]""", "cell 4 of row 1 was null")]
    [TestCase("""[{"cells":["\ud83d","1","",""]}]""", "cell 1 of row 1")]
    public void WrongRowsAreRefused(string rows, string expectedText) => Assert.That(Refusal(COLUMNS, rows), Does.Contain(expectedText));

    [Test]
    public void ARowWithAnotherNumberOfCellsIsRefusedInsteadOfFilledUp()
    {
        var refusal = Refusal(COLUMNS, """[{"cells":["a","1","","true"]},{"cells":["b","2"]},{"cells":["c","3","","",""]}]""");
        var refusalOfMany = Refusal(COLUMNS, new JsonArray([..Enumerable.Range(0, 7).Select(_ => Row("a"))]).ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("i.e., 4, but row 2 has 2, row 3 has 5. "));
            Assert.That(refusalOfMany, Does.Contain("row 5 has 1, and so on for 7 rows in all").And.Not.Contain("row 6 has"));
        }
    }

    [Test]
    public void AllWrongCellsAreReportedAtOnceWithTheRulesTheyBreak()
    {
        var refusal = Refusal(COLUMNS, """[{"cells":["a","3,50 €","25.12.2026","ja"]},{"cells":["b\u0007","1","",""]}]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("row 1, column 2 ('Preis €'): '3,50 €'; row 1, column 3 ('Datum 日本'): '25.12.2026'; row 1, column 4: 'ja'; row 2, column 1 ('Artikel'): 'b '."));
            Assert.That(refusal, Does.Contain("A number has a point").And.Contain("written like 2026-12-25").And.Contain("true or false").And.Contain("only tabs and line breaks"));
            Assert.That(refusal, Does.EndWith("An empty text leaves a cell empty."));
        }
    }

    [Test]
    public void AMistakeWhichRunsThroughAColumnIsReportedWithAFewExamplesOnly()
    {
        var rows = new JsonArray([..Enumerable.Range(1, 200).Select(index => Row("a", $"{index},5", string.Empty, string.Empty))]);

        var refusal = Refusal(COLUMNS, rows.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("row 5, column 2 ('Preis €'): '5,5', and 195 more. A number has a point"));
            Assert.That(refusal, Does.Not.Contain("row 6,").And.Not.Contain("2026-12-25"));
        }
    }

    [Test]
    public void ALongWrongCellIsCutWithoutHalvingACharacter()
    {
        var refusal = Refusal(COLUMNS, new JsonArray(Row("a", new string('x', 39) + "😀😀", string.Empty, string.Empty)).ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS));

        Assert.That(refusal, Does.Contain($"'{new string('x', 39)}...'"));
    }

    [Test]
    public void TheSchemaNamesWhatTheReaderReads()
    {
        var schema = TableArguments.AddTo(ToolParameterSchemaBuilder.Create()).Build();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()), Is.EqualTo(new[] { "columns", "rows" }));
            Assert.That(ItemProperties(schema, "columns").GetProperty("type").GetProperty("enum").EnumerateArray().Select(type => type.GetString()), Is.EqualTo(new[] { "text", "number", "date", "boolean" }));
            Assert.That(ItemProperties(schema, "rows").GetProperty("cells").GetProperty("items").GetProperty("type").GetString(), Is.EqualTo("string"));
        }
    }

    private static JsonElement ItemProperties(JsonElement schema, string argument) => schema.GetProperty("properties").GetProperty(argument).GetProperty("items").GetProperty("properties");

    private static JsonObject Row(params string[] cells) => new() { ["cells"] = new JsonArray([..cells.Select(cell => JsonValue.Create(cell))]) };

    private static TableData Read(string columns, string rows) => TableArguments.Read(DescribedToolCall.Arguments($$"""{"columns":{{columns}},"rows":{{rows}}}"""));

    private static string Refusal(string columns, string rows) => Assert.Throws<ArgumentException>(() => Read(columns, rows))!.Message;
}