using AIStudio.Tools.FileReading;

namespace AIStudio.Tests.Tools.FileReading;

/// <summary>
/// Checks which formulas stay when a part of a workbook is cut to the room there is.
/// </summary>
[TestFixture]
public sealed class FileFormulasTests
{
    private const string FIRST_SHEET = "Plan ä";
    private const string SECOND_SHEET = "日本";

    private static readonly string[] SHEET_NAMES = [FIRST_SHEET, SECOND_SHEET, "Leer"];

    [Test]
    public void ACutKeepsTheFormulasOfTheRowsInFrontOfIt()
    {
        var formulas = Formulas();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Describe(formulas.InFrontOf(SHEET_NAMES, FIRST_SHEET, 5)), Is.EqualTo($"{FIRST_SHEET}: D2:D4 =C2*Zins, E4:E4 =SUM(D$2:D4) | Zins"), "A formula which was copied beyond the cut ends in front of it.");
            Assert.That(Describe(formulas.InFrontOf(SHEET_NAMES, FIRST_SHEET, 2)), Is.EqualTo($"{FIRST_SHEET}:  | "));
            Assert.That(Describe(formulas.InFrontOf(SHEET_NAMES, SECOND_SHEET, 1)), Is.EqualTo($"{FIRST_SHEET}: D2:D9 =C2*Zins, E4:E4 =SUM(D$2:D4); {SECOND_SHEET}:  | Zins"), "The sheets in front of the cut stay whole.");
            Assert.That(Describe(formulas.InFrontOf(SHEET_NAMES, "Leer", 1)), Is.EqualTo(Describe(formulas)), "A sheet without formulas has its place in the workbook as well.");
        }
    }

    [Test]
    public void ANameStaysWhileAFormulaNeedsIt()
    {
        var formulas = Formulas();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(formulas.InFrontOf(SHEET_NAMES, SECOND_SHEET, 2).Names.Select(name => name.Name), Is.EqualTo(new[] { "Zins", "Gesamt", "Teil" }), "The name behind another name explains that one.");
            Assert.That(formulas.InFrontOf(SHEET_NAMES, FIRST_SHEET, 3).Names.Select(name => name.Name), Is.EqualTo(new[] { "Zins" }));
        }
    }

    [Test]
    public void WithoutTheFirstLineOnlyTheFormulasOfTheOtherRowsStay()
    {
        var formulas = new FileFormulas { Sheets = [Sheet(FIRST_SHEET, Formula("A", 1, 1, "=TODAY()"), Formula("D", 2, 9, "=C2*Zins"))], Names = [new() { Name = "Zins", Target = "Inputs!$B$2" }] };

        Assert.That(Describe(formulas.From(5)), Is.EqualTo($"{FIRST_SHEET}: D2:D9 =C2*Zins | Zins"), "A formula reads as the one of its first cell, also when that cell lies above the part.");
    }

    [Test]
    public void ARowCanLackItsFormulas()
    {
        var kept = Formulas().InFrontOf(SHEET_NAMES, FIRST_SHEET, 5).WithIncompleteRow(FIRST_SHEET, 5);
        var withoutAny = new FileFormulas().WithIncompleteRow(SECOND_SHEET, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Sheets.Single().IncompleteRow, Is.EqualTo(5));
            Assert.That(kept.Sheets.Single().Formulas, Has.Count.EqualTo(2));
            Assert.That(kept.InFrontOf(SHEET_NAMES, FIRST_SHEET, 5).Sheets.Single().IncompleteRow, Is.Null, "The note goes with its row.");
            Assert.That(withoutAny.Sheets.Single().SheetName, Is.EqualTo(SECOND_SHEET));
        }
    }

    private static FileFormulas Formulas() => new()
    {
        Sheets = [Sheet(FIRST_SHEET, Formula("D", 2, 9, "=C2*Zins"), Formula("E", 4, 4, "=SUM(D$2:D4)")), Sheet(SECOND_SHEET, Formula("A", 1, 1, "=GESAMT/2"))],
        Names = [new() { Name = "Zins", Target = "Inputs!$B$2" }, new() { Name = "Gesamt", Target = "SUM(Teil)" }, new() { Name = "Teil", Target = "Inputs!$B$3:$B$4" }],
    };

    private static FileSheetFormulas Sheet(string name, params FileFormula[] formulas) => new() { SheetName = name, FirstColumn = "A", Formulas = [..formulas] };

    private static FileFormula Formula(string column, int firstRow, int lastRow, string formula) => new() { Column = column, FirstRow = firstRow, LastRow = lastRow, Formula = formula };

    private static string Describe(FileFormulas formulas) => $"{string.Join("; ", formulas.Sheets.Select(sheet => $"{sheet.SheetName}: {string.Join(", ", sheet.Formulas.Select(formula => $"{formula.Column}{formula.FirstRow}:{formula.Column}{formula.LastRow} {formula.Formula}"))}"))} | {string.Join(", ", formulas.Names.Select(name => name.Name))}";
}