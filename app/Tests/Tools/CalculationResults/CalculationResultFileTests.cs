using System.Text.Json;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks the file of a calculation result: what it looks like, that every value comes back, and which files are refused.
/// </summary>
[TestFixture]
public sealed class CalculationResultFileTests
{
    private static readonly CalculationResultHeader VECTOR = new()
    {
        Id = "r1",
        Name = "result",
        Tool = "linear_algebra",
        Operation = "scale_vector",
        Created = new DateTimeOffset(2026, 12, 27, 10, 15, 0, TimeSpan.Zero),
        Kind = CalculationResultKind.VECTOR,
        RowCount = 2,
        ColumnCount = 1,
        Digits = 15,
        Condition = "not a = 0",
        Verification = SymbolicVerification.PASSED,
    };

    private static readonly CalculationResultRow[] VECTOR_ROWS =
    [
        new() { Exact = ["sqrt(2)"], Decimals = ["1.41421356237310"] },
        new() { Exact = ["1/3"], Decimals = ["0.333333333333333"] },
    ];

    private const string VECTOR_FILE = """
                                       {
                                         "version": 1,
                                         "id": "r1",
                                         "name": "result",
                                         "tool": "linear_algebra",
                                         "operation": "scale_vector",
                                         "created": "2026-12-27T10:15:00+00:00",
                                         "kind": "vector",
                                         "rowCount": 2,
                                         "columnCount": 1,
                                         "digits": 15,
                                         "condition": "not a = 0",
                                         "verification": "passed",
                                         "data": [
                                           {"exact":["sqrt(2)"],"decimals":["1.41421356237310"]},
                                           {"exact":["1/3"],"decimals":["0.333333333333333"]}
                                         ]
                                       }
                                       """;

    private string folder = null!;

    private string FilePath => Path.Combine(this.folder, "r1.json");

    [SetUp]
    public void CreateFolder() => this.folder = Directory.CreateTempSubdirectory("calculation-results-").FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(this.folder, true);

    /// <summary>
    /// The lines are a part of the format: every version of AI Studio, and Rust as well, reads the file line by line.
    /// </summary>
    [Test]
    public async Task TheFileHasTheHeaderFirstAndThenOneLineForEachRow()
    {
        var isWritten = await this.WriteAsync(VECTOR, VECTOR_ROWS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isWritten, Is.True);
            Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(VECTOR_FILE.ReplaceLineEndings("\n")));
            Assert.That(Directory.GetFiles(this.folder), Has.Length.EqualTo(1), "No temporary file stays behind.");
        }
    }

    [Test]
    public async Task AVectorComesBackAsItWas()
    {
        await this.WriteAsync(VECTOR, VECTOR_ROWS);

        await using var reader = await CalculationResultReader.OpenAsync(this.FilePath, CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.Header, Is.EqualTo(VECTOR with { Version = CalculationResultFile.VERSION }));
            Assert.That(rows.Select(row => row.Exact!.Single()), Is.EqualTo(new[] { "sqrt(2)", "1/3" }));
            Assert.That(rows.Select(row => row.Decimals!.Single()), Is.EqualTo(new[] { "1.41421356237310", "0.333333333333333" }));
        }
    }

    [Test]
    public async Task AMatrixKeepsMissingValuesAndTextsInAnyScript()
    {
        var header = VECTOR with { Kind = CalculationResultKind.MATRIX, RowCount = 2, ColumnCount = 3, Digits = null, Condition = null };
        await this.WriteAsync(header, [new() { Exact = ["α + 1", null, "\"<&>\""] }, new() { Decimals = ["1.5", "-2 + 3i", null] }]);

        await using var reader = await CalculationResultReader.OpenAsync(this.FilePath, CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.Header.Digits, Is.Null);
            Assert.That(reader.Header.Condition, Is.Null);
            Assert.That(rows[0].Exact, Is.EqualTo(new[] { "α + 1", null, "\"<&>\"" }));
            Assert.That(rows[0].Decimals, Is.Null);
            Assert.That(rows[1].Exact, Is.Null);
            Assert.That(rows[1].Decimals, Is.EqualTo(new[] { "1.5", "-2 + 3i", null }));
            Assert.That(await File.ReadAllTextAsync(this.FilePath), Does.Contain("α + 1").And.Not.Contain("digits"), "People who look into the chat folder can read the file.");
        }
    }

    [Test]
    public async Task AWrittenFileIsOneJSONObject()
    {
        await this.WriteAsync(VECTOR, VECTOR_ROWS);

        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(this.FilePath));

        Assert.That(json.RootElement.GetProperty("data").GetArrayLength(), Is.EqualTo(2));
    }

    /// <summary>
    /// The values are fine whatever the file says about their check, so nobody has to do without them.
    /// </summary>
    [TestCase(",\n  \"verification\": \"passed\"", "", TestName = "A file without a verification counts as not checked")]
    [TestCase("\"verification\": \"passed\"", "\"verification\": \"certified\"", TestName = "A verification nobody knows counts as not checked")]
    public async Task WhatNobodyKnowsAboutTheCheckIsNoReasonToRefuseTheFile(string original, string replacement)
    {
        var text = VECTOR_FILE.ReplaceLineEndings("\n");
        Assert.That(text, Does.Contain(original));
        await this.WriteTextAsync(text.Replace(original, replacement, StringComparison.Ordinal));

        await using var reader = await CalculationResultReader.OpenAsync(this.FilePath, CancellationToken.None);

        Assert.That(reader.Header.Verification, Is.EqualTo(SymbolicVerification.NOT_POSSIBLE));
    }

    /// <summary>
    /// A later version may add a property to the header or to a row, such as the columns of a table.
    /// </summary>
    [Test]
    public async Task UnknownPropertiesAreSkipped()
    {
        await this.WriteTextAsync(VECTOR_FILE
            .Replace("\"digits\": 15,", "\"digits\": 15,\n  \"columns\": [ { \"name\": \"Year\" } ],", StringComparison.Ordinal)
            .Replace("{\"exact\":[\"1/3\"]", "{\"unit\":\"m\",\"exact\":[\"1/3\"]", StringComparison.Ordinal));

        await using var reader = await CalculationResultReader.OpenAsync(this.FilePath, CancellationToken.None);

        Assert.That(await reader.ReadRowsAsync().CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task AFileWithWindowsLineEndingsIsRead()
    {
        await this.WriteTextAsync(VECTOR_FILE.ReplaceLineEndings("\r\n"));

        await using var reader = await CalculationResultReader.OpenAsync(this.FilePath, CancellationToken.None);

        Assert.That(await reader.ReadRowsAsync().CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public Task AMissingFileIsNamedAsSuch() => this.AssertRefusedAsync(CalculationResultIssue.MISSING);

    [Test]
    public async Task AFileOfANewerVersionIsNamedAsSuch()
    {
        await this.WriteTextAsync(VECTOR_FILE.Replace("\"version\": 1", "\"version\": 2", StringComparison.Ordinal));

        await this.AssertRefusedAsync(CalculationResultIssue.FROM_NEWER_VERSION);
    }

    /// <summary>
    /// A new kind needs no new version, so the kind alone may tell that a newer version of AI Studio wrote the file.
    /// </summary>
    [Test]
    public async Task AFileOfAnUnknownKindIsNamedAsOneOfANewerVersion()
    {
        await this.WriteTextAsync(VECTOR_FILE
            .Replace("\"kind\": \"vector\"", "\"kind\": \"table\"", StringComparison.Ordinal)
            .Replace("\"columnCount\": 1", "\"columnCount\": 0", StringComparison.Ordinal));

        await this.AssertRefusedAsync(CalculationResultIssue.FROM_NEWER_VERSION);
    }

    [TestCase("\"version\": 1,", "", TestName = "Refuses a file without a version")]
    [TestCase("\"kind\": \"vector\",", "", TestName = "Refuses a file without a kind")]
    [TestCase("\"kind\": \"vector\"", "\"kind\": 1", TestName = "Refuses a kind which is a number")]
    [TestCase("\"rowCount\": 2", "\"rowCount\": 3", TestName = "Refuses fewer rows than the header says")]
    [TestCase("\"rowCount\": 2", "\"rowCount\": 1", TestName = "Refuses more rows than the header says")]
    [TestCase("\"rowCount\": 2", "\"rowCount\": -1", TestName = "Refuses a negative number of rows")]
    [TestCase("\"columnCount\": 1", "\"columnCount\": 2", TestName = "Refuses a vector with two columns")]
    [TestCase("[\"1/3\"]", "[\"1/3\",\"2/3\"]", TestName = "Refuses a row with too many values")]
    [TestCase("{\"exact\":[\"1/3\"],\"decimals\":[\"0.333333333333333\"]}", "{}", TestName = "Refuses a row without values")]
    [TestCase("{\"exact\":[\"1/3\"],\"decimals\":[\"0.333333333333333\"]}", "null", TestName = "Refuses a row which is null")]
    [TestCase("[\"1/3\"]", "[\"1/3\"", TestName = "Refuses a row which is no JSON")]
    [TestCase("\n  ]\n}", "", TestName = "Refuses a file which ends within its rows")]
    [TestCase("\"data\": [", "\"rows\": [", TestName = "Refuses a file without data")]
    public async Task ADamagedFileIsRefused(string original, string replacement)
    {
        var text = VECTOR_FILE.ReplaceLineEndings("\n");
        Assert.That(text, Does.Contain(original));
        await this.WriteTextAsync(text.Replace(original, replacement, StringComparison.Ordinal));

        await this.AssertRefusedAsync(CalculationResultIssue.UNREADABLE);
    }

    /// <summary>
    /// No tool writes such a text, and a single one would fill the context of the model.
    /// </summary>
    [TestCase("[\"1/3\"]", "[\"{0}\"]", TestName = "Refuses an endless exact entry")]
    [TestCase("[\"0.333333333333333\"]", "[\"{0}\"]", TestName = "Refuses an endless decimal")]
    [TestCase("\"operation\": \"scale_vector\"", "\"operation\": \"{0}\"", TestName = "Refuses an endless operation")]
    [TestCase("\"verification\": \"passed\"", "\"verification\": \"{0}\"", TestName = "Refuses an endless verification")]
    public Task AFileWithAnEndlessTextIsRefused(string original, string replacement) => this.ADamagedFileIsRefused(original, replacement.Replace("{0}", new('1', CalculationResultLimits.MAX_TEXT_LENGTH + 1), StringComparison.Ordinal));

    [Test]
    public async Task TheLongestPossibleTextsComeBack()
    {
        var longest = new string('1', CalculationResultLimits.MAX_TEXT_LENGTH);
        await this.WriteAsync(VECTOR with { RowCount = 1, Condition = longest }, [new() { Exact = [longest] }]);

        await using var reader = await CalculationResultReader.OpenAsync(this.FilePath, CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.Header.Condition, Is.EqualTo(longest));
            Assert.That(rows.Single().Exact, Is.EqualTo(new[] { longest }));
        }
    }

    [Test]
    public Task ATooLongTextIsAMistakeOfTheCaller() => Assert.ThatAsync(() => this.WriteAsync(VECTOR with { Condition = new('1', CalculationResultLimits.MAX_TEXT_LENGTH + 1) }, VECTOR_ROWS), Throws.InvalidOperationException);

    [Test]
    public async Task AFileWithInvalidBytesIsRefused()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(VECTOR_FILE);
        bytes[VECTOR_FILE.IndexOf("scale_vector", StringComparison.Ordinal)] = 0xFF;
        await File.WriteAllBytesAsync(this.FilePath, bytes);

        await this.AssertRefusedAsync(CalculationResultIssue.UNREADABLE);
    }

    [Test]
    public async Task ATooLargeFileIsRefusedBeforeItIsRead()
    {
        await using (var file = File.Create(this.FilePath))
            file.SetLength(CalculationResultLimits.MAX_FILE_BYTES + 1);

        await this.AssertRefusedAsync(CalculationResultIssue.UNREADABLE);
    }

    [Test]
    public async Task AResultWhichIsTooLargeLeavesNoFileBehind()
    {
        await this.WriteAsync(VECTOR, VECTOR_ROWS);
        var size = new FileInfo(this.FilePath).Length;
        File.Delete(this.FilePath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.WriteAsync(VECTOR, VECTOR_ROWS, size - 1), Is.False);
            Assert.That(await this.WriteAsync(VECTOR, VECTOR_ROWS, 10), Is.False);
            Assert.That(Directory.GetFiles(this.folder), Is.Empty);
            Assert.That(await this.WriteAsync(VECTOR, VECTOR_ROWS, size), Is.True);
        }
    }

    /// <summary>
    /// Nobody should compute for minutes, only to hear that the numbers do not fit.
    /// </summary>
    [Test]
    public async Task TheLargestTableOfNumbersFitsIntoAFile()
    {
        const string LONGEST_NUMBER = "-1.23456789012345e-308";
        var row = new CalculationResultRow { Decimals = [..Enumerable.Repeat(LONGEST_NUMBER, CalculationResultLimits.MAX_TABLE_COLUMNS)] };
        var header = VECTOR with { Kind = CalculationResultKind.MATRIX, RowCount = 1, ColumnCount = CalculationResultLimits.MAX_TABLE_COLUMNS };

        await this.WriteAsync(header, [row]);
        var sizeWithOneRow = new FileInfo(this.FilePath).Length;
        await this.WriteAsync(header with { RowCount = 2 }, [row, row]);
        var sizeOfRow = new FileInfo(this.FilePath).Length - sizeWithOneRow;

        Assert.That(sizeWithOneRow + sizeOfRow * CalculationResultLimits.MAX_TABLE_ROWS, Is.LessThan(CalculationResultLimits.MAX_FILE_BYTES));
    }

    [TestCase(1)]
    [TestCase(3)]
    public Task RowsWhichDoNotFitTheHeaderAreAMistakeOfTheCaller(int rowCount) => Assert.ThatAsync(() => this.WriteAsync(VECTOR with { RowCount = rowCount }, VECTOR_ROWS), Throws.InvalidOperationException);

    private Task<bool> WriteAsync(CalculationResultHeader header, IEnumerable<CalculationResultRow> rows, long maxBytes = CalculationResultLimits.MAX_FILE_BYTES) => CalculationResultFile.WriteAsync(this.FilePath, header, rows, maxBytes, NullLogger.Instance, CancellationToken.None);

    private Task WriteTextAsync(string text) => File.WriteAllTextAsync(this.FilePath, text);

    private async Task AssertRefusedAsync(CalculationResultIssue issue)
    {
        var exception = await Assert.ThrowsAsync<CalculationResultException>(async () =>
        {
            await using var reader = await CalculationResultReader.OpenAsync(this.FilePath, CancellationToken.None);
            await reader.ReadRowsAsync().CountAsync();
        });

        Assert.That(exception?.Issue, Is.EqualTo(issue));
    }
}