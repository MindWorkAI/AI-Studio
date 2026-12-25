using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks that no formula goes into a file without its result.
/// </summary>
[TestFixture]
public sealed class ComputedTableTests
{
    private static readonly TableData TABLE = new([new("Text", TableColumnType.TEXT), new("Wert", TableColumnType.NUMBER)], [["=B2", "=1+1"], ["", "2"], ["", "=B2"]]);

    [Test]
    public void EveryFormulaIsFoundInItsCell()
    {
        var computed = new ComputedTable(TABLE, [Result(4, 2.0), Result(2, 2.0)], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(computed.CellAt(0, 1).Formula?.Cell.Name, Is.EqualTo("B2"));
            Assert.That(computed.CellAt(2, 1).Formula?.Cell.Name, Is.EqualTo("B4"));
            Assert.That(computed.CellAt(1, 1), Is.EqualTo(new TableCell(TableColumnType.NUMBER, "2")));
            Assert.That(computed.CellAt(0, 0), Is.EqualTo(new TableCell(TableColumnType.TEXT, "=B2")), "In a column of texts, it is a text.");
            Assert.That(computed.Results.Select(result => result.Cell.Name), Is.EqualTo(new[] { "B2", "B4" }));
        }
    }

    [TestCase(TableColumnType.NUMBER, 0.30000000000000004, "0.3", TableColumnType.NUMBER)]
    [TestCase(TableColumnType.NUMBER, -0.0, "0", TableColumnType.NUMBER)]
    [TestCase(TableColumnType.NUMBER, 1.5E+20, "1.5E+20", TableColumnType.NUMBER)]
    [TestCase(TableColumnType.NUMBER, 46_381.0, "46381", TableColumnType.NUMBER)]
    [TestCase(TableColumnType.DATE, 46_381.0, "2026-12-25", TableColumnType.DATE)]
    [TestCase(TableColumnType.DATE, 61.0, "1900-03-01", TableColumnType.DATE)]
    [TestCase(TableColumnType.DATE, 2_958_465.0, "9999-12-31", TableColumnType.DATE)]
    [TestCase(TableColumnType.DATE, 60.0, "60", TableColumnType.NUMBER, Description = "Excel takes this day for 29 February 1900, which never was.")]
    [TestCase(TableColumnType.DATE, 2_958_466.0, "2958466", TableColumnType.NUMBER)]
    [TestCase(TableColumnType.DATE, 46_381.5, "46381.5", TableColumnType.NUMBER, Description = "A time of a day is no day.")]
    public void ANumberLooksLikeItsColumnSays(object columnType, double number, string expectedText, object expectedType)
    {
        var cell = CellOf((TableColumnType)columnType, SpreadsheetCell.Of(number));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cell.Text, Is.EqualTo(expectedText));
            Assert.That(cell.Type, Is.EqualTo(expectedType));
            Assert.That(cell.Formula?.Value.Number, Is.EqualTo(number), "The exact number stays known.");
        }
    }

    [Test]
    public void AnyOtherResultStaysWhatItIs()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(CellOf(TableColumnType.NUMBER, new(SpreadsheetCellKind.TEXT, Text: string.Empty)) with { Formula = null }, Is.EqualTo(new TableCell(TableColumnType.TEXT, string.Empty)));
            Assert.That(CellOf(TableColumnType.DATE, new(SpreadsheetCellKind.TEXT, Text: "offen 日本")) with { Formula = null }, Is.EqualTo(new TableCell(TableColumnType.TEXT, "offen 日本")));
            Assert.That(CellOf(TableColumnType.FORMULA, SpreadsheetCell.Of(true)) with { Formula = null }, Is.EqualTo(new TableCell(TableColumnType.BOOLEAN, "true")));
        }
    }

    [Test]
    public void AFormulaWithoutAResultIsRefused()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => ComputedTable.WithoutFormulas(TABLE), Throws.ArgumentException);
            Assert.That(() => new ComputedTable(TABLE, [Result(2, 2.0)], []), Throws.ArgumentException);
            Assert.That(() => new ComputedTable(TABLE, [Result(2, 2.0), new(new(4, 2), "B2", SpreadsheetCell.EMPTY)], []), Throws.ArgumentException);
            Assert.That(() => new ComputedTable(TABLE, [Result(2, 2.0), Result(3, 2.0)], []).CellAt(2, 1), Throws.InvalidOperationException, "The result belongs to another cell.");
        }
    }

    [Test]
    public void AnInputValueWithoutANameIsRefused() => Assert.That(() => ComputedTable.WithoutFormulas(new TableData([new("Wert", TableColumnType.NUMBER)], []) { Inputs = [new("Zinssatz", TableColumnType.NUMBER, "1")] }), Throws.ArgumentException);

    [Test]
    public void AnInputValueWhichNoFormulaUsesIsFound()
    {
        string[] names = ["Überschuss", "Zins", "Zinssatz.Neu", "Text", "日本"];
        var table = new TableData([new("Wert", TableColumnType.NUMBER)], [["=1"], ["=1"]]) { Inputs = [..names.Select(name => new TableInput(name, TableColumnType.NUMBER, "1"))] };

        var computed = new ComputedTable(table, [new(new(2, 1), "A3*überschuss+Zinssatz.Neu", SpreadsheetCell.Of(1)), new(new(3, 1), "IF(1=1,\"Text \"\"Zins\"\"\",日本)", SpreadsheetCell.Of(1))], names);

        Assert.That(computed.FindUnusedInputs(), Is.EqualTo(new[] { "Zins", "Text" }), "Neither a part of a longer name nor a quoted text is a use.");
    }

    private static TableCell CellOf(TableColumnType columnType, SpreadsheetCell result) => new ComputedTable(new([new("Wert", columnType)], [["=1+1"]]), [new(new(2, 1), "1+1", result)], []).CellAt(0, 0);

    private static FormulaResult Result(int row, double value) => new(new(row, 2), "1+1", SpreadsheetCell.Of(value));
}