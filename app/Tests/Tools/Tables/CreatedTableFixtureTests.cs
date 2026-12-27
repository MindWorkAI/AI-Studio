using System.IO.Compression;
using System.Runtime.CompilerServices;

using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks that the runtime tests how it reads a file which AI Studio writes today.
/// </summary>
/// <remarks>
/// A model which adds a column to an Excel file reads the formulas of the file first and passes them on to Create Table.
/// So a file which AI Studio wrote has to give the very formulas and names it was written with. The app writes it, while
/// the runtime reads it, so neither can check the way there and back alone: this test keeps the file of the runtime tests
/// up to date, and the runtime reads it in runtime/src/file_data/readers/spreadsheet/formulas.rs.<br/><br/>
/// When the writer changes on purpose, delete the file and run this test twice: it writes a new one and fails once.
/// </remarks>
[TestFixture]
public sealed class CreatedTableFixtureTests
{
    private const string SHEET_NAME = "Sparrechner ä ß 日本";

    private static readonly DateTime CREATED = new(2026, 12, 26, 9, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task TheRuntimeTestsReadAFileAsTheAppWritesIt()
    {
        using var current = new MemoryStream();
        WorkbookWriter.Write(current, SavingsPlan(), SHEET_NAME, string.Empty, CREATED, CancellationToken.None);
        current.Position = 0;

        var path = FixturePath();
        if (!File.Exists(path))
        {
            await File.WriteAllBytesAsync(path, current.ToArray());
            Assert.Fail($"There was no file yet, so one was written to {path}. Run the tests of the runtime and commit it, then this test turns green.");
        }

        await using var recorded = File.OpenRead(path);
        Assert.That(await PartsOfAsync(current), Is.EqualTo(await PartsOfAsync(recorded)), $"AI Studio writes Excel files differently now. Delete {path} and run this test again to renew it.");
    }

    /// <summary>
    /// A savings plan with everything a formula can bring along: input values with names in several scripts, formulas copied
    /// downwards next to others which stand alone, a text, fixed references, and a function which Excel stores with a prefix.
    /// </summary>
    private static ComputedTable SavingsPlan()
    {
        var euro = TableNumberFormat.TryRead("#,##0.00 €", out var format) ? format : throw new AssertionException("The format is unknown.");
        var table = new TableData(
            [
                new("Jahr", TableColumnType.NUMBER),
                new("Einzahlung", TableColumnType.FORMULA, euro),
                new("Zinsen", TableColumnType.FORMULA, euro),
                new("Guthaben", TableColumnType.FORMULA, euro),
                new("Urteil", TableColumnType.FORMULA),
                new("Guthaben 2028", TableColumnType.FORMULA, euro),
            ],
            [
                ["2026", "=Rate_für_日本*12", "=Startkapital*Zinssatz", "=Startkapital+B2+C2", "=IF(D2>=MAX(D$2:D$5),\"höchstes ß 日本\",\"\")", "=XLOOKUP(2028,A2:A5,D2:D5)"],
                ["2027", "=Rate_für_日本*12", "=D2*Zinssatz", "=D2+B3+C3", "=IF(D3>=MAX(D$2:D$5),\"höchstes ß 日本\",\"\")", ""],
                ["2028", "=Rate_für_日本*12", "=D3*Zinssatz", "=D3+B4+C4", "=IF(D4>=MAX(D$2:D$5),\"höchstes ß 日本\",\"\")", ""],
                ["2029", "=Rate_für_日本*12", "=D4*Zinssatz", "=D4+B5+C5", "=IF(D5>=MAX(D$2:D$5),\"höchstes ß 日本\",\"\")", ""],
            ])
        {
            Inputs = [new("Startkapital", TableColumnType.NUMBER, "1000", euro), new("Zinssatz", TableColumnType.NUMBER, "0.03"), new("Rate_für_日本", TableColumnType.NUMBER, "100", euro)],
        };

        double[] interest = [30, 66.9, 104.907, 144.05421];
        double[] balances = [2230, 3496.9, 4801.807, 6145.86121];
        var results = new List<FormulaResult> { Result(2, 6, "_xlfn.XLOOKUP(2028,A2:A5,D2:D5)", SpreadsheetCell.Of(balances[2])) };
        for (var index = 0; index < table.Rows.Count; index++)
        {
            var row = index + 2;
            results.Add(Result(row, 2, table.Rows[index][1][1..], SpreadsheetCell.Of(1200.0)));
            results.Add(Result(row, 3, table.Rows[index][2][1..], SpreadsheetCell.Of(interest[index])));
            results.Add(Result(row, 4, table.Rows[index][3][1..], SpreadsheetCell.Of(balances[index])));
            results.Add(Result(row, 5, table.Rows[index][4][1..], new(SpreadsheetCellKind.TEXT, Text: index == 3 ? "höchstes ß 日本" : string.Empty)));
        }

        return new(table, results, [..table.Inputs.Select(input => input.Name)]);
    }

    private static FormulaResult Result(int row, int column, string formula, SpreadsheetCell value) => new(new(row, column), formula, value);

    /// <summary>
    /// The parts of a file with their texts, since the bytes of the file differ with the compression.
    /// </summary>
    private static async Task<List<string>> PartsOfAsync(Stream file)
    {
        await using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        var parts = new List<string>();
        foreach (var entry in archive.Entries)
        {
            await using var stream = await entry.OpenAsync();
            using var reader = new StreamReader(stream);
            parts.Add($"{entry.FullName}\n{await reader.ReadToEndAsync()}");
        }

        return parts;
    }

    private static string FixturePath([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "..", "runtime", "tests", "fixtures", "spreadsheets", "created_table.xlsx"));
}