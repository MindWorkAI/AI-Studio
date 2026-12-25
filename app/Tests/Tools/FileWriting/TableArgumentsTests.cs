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
        var table = Read(COLUMNS, """[["007"," +3.50 ","2026-12-25","TRUE"],[" Größe\nM ","","",""]]""");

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
    [TestCase("""[{"name":"Preis","type":"currency"}]""", "text, number, date, boolean, or formula")]
    [TestCase("""[{"name":5,"type":"text"}]""", "the string 'name'")]
    [TestCase("""[{"name":"Artikel\nnummer","type":"text"}]""", "column 1 was named 'Artikel nummer'")]
    [TestCase("""[{"name":"","type":"text"},{"name":" ","type":"text"}]""", "no header")]
    public void WrongColumnsAreRefused(string columns, string expectedText) => Assert.That(Refusal(columns, "[]"), Does.Contain(expectedText));

    [TestCase("null", "Missing required argument 'rows'")]
    [TestCase("\"a\"", "must be a list of lists")]
    [TestCase("""["0","1","",""]""", """must be a whole row, i.e., a list with one string for each column, such as [["Berlin", "-1234.5"], ["Paris", "9"]] for two rows of two columns, but value 1 was "0".""")]
    [TestCase("""[["a","1","",""],{"cells":["b","2","",""]}]""", "but value 2 was {\"cells\":")]
    [TestCase("""[[7,"1","",""]]""", "row 1, column 1 ('Artikel'): '7'. A column of the type text takes only strings")]
    [TestCase("""[[true,"1","",""]]""", "row 1, column 1 ('Artikel'): 'true'. A column of the type text takes only strings")]
    [TestCase("""[["\ud83d","1","",""]]""", "row 1, column 1 ('Artikel')")]
    [TestCase("""[["a",true,"",""]]""", "row 1, column 2 ('Preis €'): 'true'. A number has a point")]
    [TestCase("""[["a",[1],"",""]]""", "row 1, column 2 ('Preis €'): '[1]'. A number has a point")]
    [TestCase("""[["a","1",20261225,""]]""", "row 1, column 3 ('Datum 日本'): '20261225'. A date is a day")]
    [TestCase("""[["a","1","",1]]""", "row 1, column 4: '1'. A boolean is true or false")]
    [TestCase("""[["a","1","",null]]""", "row 1, column 4: 'null'. A boolean is true or false. An empty text leaves a cell empty.")]
    public void WrongRowsAreRefused(string rows, string expectedText) => Assert.That(Refusal(COLUMNS, rows), Does.Contain(expectedText));

    [Test]
    public void NumbersAndBooleansOfTheirColumnsNeedNoQuotesAndStayAsTheyWereWritten()
    {
        var table = Read(COLUMNS, """[["01.11.",5.8,"",true],["02.11.",5.80,"",false],["03.11.",-0.1234567890123456789,"",true],["04.11.",123456789012345678901234567890,"",true],["05.11.",1.5E-7,"",true]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.Rows.Select(row => row[1]), Is.EqualTo(new[] { "5.8", "5.80", "-0.1234567890123456789", "123456789012345678901234567890", "1.5E-7" }), "A double would change the last digits.");
            Assert.That(table.Rows.Select(row => row[3]), Is.EqualTo(new[] { "true", "false", "true", "true", "true" }));
        }
    }

    [Test]
    public void ARowWithAnotherNumberOfCellsIsRefusedInsteadOfFilledUp()
    {
        var refusal = Refusal(COLUMNS, """[["a","1","","true"],["b","2"],["c","3","","",""]]""");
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
        var refusal = Refusal(COLUMNS, """[["a","3,50 €","25.12.2026","ja"],["b\u0007","1","",""]]""");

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
            Assert.That(ItemsOf(schema, "columns").GetProperty("properties").GetProperty("type").GetProperty("enum").EnumerateArray().Select(type => type.GetString()), Is.EqualTo(new[] { "text", "number", "date", "boolean", "formula" }));
            Assert.That(ItemsOf(schema, "columns").GetProperty("required").EnumerateArray().Select(name => name.GetString()), Is.EqualTo(new[] { "name", "type", "format" }));
            Assert.That(ItemsOf(schema, "inputs").GetProperty("required").EnumerateArray().Select(name => name.GetString()), Is.EqualTo(new[] { "name", "type", "value", "format" }));
            Assert.That(ItemsOf(schema, "inputs").GetProperty("properties").GetProperty("type").GetProperty("enum").EnumerateArray().Select(type => type.GetString()), Is.EqualTo(new[] { "text", "number", "date", "boolean" }));
            Assert.That(ItemsOf(schema, "rows").GetRawText(), Is.EqualTo("""{"type":"array","items":{"type":"string"}}"""));
        }
    }

    [Test]
    public void AFormulaStaysAsItWasWritten()
    {
        var table = Read("""[{"name":"Text","type":"text"},{"name":"Wert","type":"number"},{"name":"Urteil","type":"formula"}]""", """[["=B2"," =2*Zinssatz ","=IF(B2>1,\"hoch\",\"日本\")"],["","",""]]""", """[{"name":" Zinssatz ","type":"number","value":0.030},{"name":"Überschuss","type":"boolean","value":"TRUE"},{"name":"Beginn","type":"date","value":"2026-12-25"},{"name":"Hinweis","type":"text","value":"=1+1"}]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.Rows[0], Is.EqualTo(new[] { "=B2", "=2*Zinssatz", "=IF(B2>1,\"hoch\",\"日本\")" }));
            Assert.That(table.CountFormulas(), Is.EqualTo(2));
            Assert.That(table.CountTextsLikeFormulas(), Is.EqualTo(1));
            Assert.That(table.Inputs, Is.EqualTo(new TableInput[] { new("Zinssatz", TableColumnType.NUMBER, "0.030"), new("Überschuss", TableColumnType.BOOLEAN, "true"), new("Beginn", TableColumnType.DATE, "2026-12-25"), new("Hinweis", TableColumnType.TEXT, "=1+1") }));
        }
    }

    [TestCase("""{"name":"Zins","type":"number","value":"1"}""", "a list of objects")]
    [TestCase("""["Zins"]""", "Every value of argument 'inputs' must be an object")]
    [TestCase("""[{"name":" ","type":"number","value":"1"}]""", "but value 1 was")]
    [TestCase("""[{"name":"Zins","type":"formula","value":"=1"}]""", "but value 1 was")]
    [TestCase("""[{"name":"Zins","type":"number","value":"1"},{"name":"Zins","type":"number"}]""", "but value 2 was")]
    [TestCase("""[{"name":"Zins","type":"number","value":"3 %"}]""", "The input value 'Zins' cannot be '3 %'. A number has a point")]
    [TestCase("""[{"name":"Zins","type":"number","value":null}]""", "The input value 'Zins' cannot be 'null'.")]
    [TestCase("""[{"name":"Zins","type":"number","value":"=1/3"}]""", "cannot be '=1/3'. An input value is neither empty nor a formula.")]
    [TestCase("""[{"name":"Zins","type":"number","value":" "}]""", "An input value is neither empty nor a formula.")]
    [TestCase("""[{"name":"Zins","type":"text","value":7}]""", "takes only strings")]
    public void WrongInputValuesAreRefused(string inputs, string expectedText) => Assert.That(Assert.Throws<ArgumentException>(() => Read(COLUMNS, "[]", inputs))!.Message, Does.Contain(expectedText));

    [Test]
    public void NumbersHaveAFormatWhenTheModelNamesOne()
    {
        var table = Read(
            """[{"name":"Artikel","type":"text","format":" "},{"name":"Preis","type":"number","format":" #,##0.00 € "},{"name":"Anteil","type":"formula","format":"0.0%"},{"name":"Jahr","type":"number","format":""},{"name":"Menge","type":"number","format":null},{"name":"Tag","type":"date"}]""",
            "[]",
            """[{"name":"Zinssatz","type":"number","value":0.03,"format":"0.0%"},{"name":"Beginn","type":"date","value":"2026-12-25","format":""}]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.Columns.Select(column => column.Format?.Code), Is.EqualTo(new[] { null, "#,##0.00\" €\"", "0.0%", null, null, null }));
            Assert.That(table.Inputs.Select(input => input.Format?.Code), Is.EqualTo(new[] { "0.0%", null }));
        }
    }

    [TestCase("""{"name":"Preis","type":"number","format":"#.##0,00 €"}""", """The 'format' of column 2 cannot be "#.##0,00 €". A format is 0 or #,##0""")]
    [TestCase("""{"name":"Preis","type":"formula","format":"General"}""", "An empty string stands for no format.")]
    [TestCase("""{"name":"Preis","type":"number","format":2}""", "The 'format' of column 2 cannot be 2. A format is")]
    [TestCase("""{"name":"Tag","type":"date","format":"yyyy-mm-dd"}""", """but the one of column 2 was "yyyy-mm-dd", although its type is neither number nor formula.""")]
    [TestCase("""{"name":"Nr.","type":"text","format":"0"}""", "Only numbers have a 'format'")]
    public void AWrongFormatIsRefused(string column, string expectedText) => Assert.That(Refusal($$"""[{"name":"Artikel","type":"text"},{{column}}]""", "[]"), Does.Contain(expectedText));

    [TestCase("number", "0.03", "0,0 %", "The 'format' of the input value 'Zins' cannot be \"0,0 %\".")]
    [TestCase("boolean", "true", "0", "but the one of the input value 'Zins' was \"0\"")]
    public void AWrongFormatOfAnInputValueIsRefused(string type, string value, string format, string expectedText) => Assert.That(Assert.Throws<ArgumentException>(() => Read(COLUMNS, "[]", $$"""[{"name":"Zins","type":"{{type}}","value":"{{value}}","format":"{{format}}"}]"""))!.Message, Does.Contain(expectedText));

    private static JsonElement ItemsOf(JsonElement schema, string argument) => schema.GetProperty("properties").GetProperty(argument).GetProperty("items");

    private static JsonNode Row(params string[] cells) => new JsonArray([..cells.Select(cell => JsonValue.Create(cell))]);

    private static TableData Read(string columns, string rows, string inputs = "null") => TableArguments.Read(DescribedToolCall.Arguments($$"""{"columns":{{columns}},"rows":{{rows}},"inputs":{{inputs}}}"""));

    private static string Refusal(string columns, string rows) => Assert.Throws<ArgumentException>(() => Read(columns, rows))!.Message;
}