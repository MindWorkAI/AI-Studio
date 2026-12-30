using System.Globalization;

using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks how the results of a chat are stored, numbered, and opened again, before and after the chat has a folder.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class CalculationResultStoreTests
{
    private static readonly TableColumn[] TABLE_COLUMNS = [new("Year", TableColumnType.NUMBER), new("Balance", TableColumnType.NUMBER), new("Note", TableColumnType.TEXT)];

    private string? previousDataDirectory;

    private string dataDirectory = null!;

    [SetUp]
    public void CreateDataDirectory()
    {
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.dataDirectory = Directory.CreateTempSubdirectory("calculation-result-store-").FullName;
        SettingsManager.DataDirectory = this.dataDirectory;
        TemporaryFiles.Initialize(this.dataDirectory, NullLogger.Instance);
    }

    [TearDown]
    public void DeleteDataDirectory()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        TemporaryFiles.Initialize(TestHost.DATA_DIRECTORY, NullLogger.Instance);
        Directory.Delete(this.dataDirectory, true);
    }

    [Test]
    public async Task AResultComesBackByItsReference()
    {
        var chat = CreateChat();

        var result = await StoreAsync(chat);

        await using var reader = await StoreOf(chat).OpenAsync(result, CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(new StoredCalculationResult
            {
                Id = "r1",
                ToolCallId = "call-1",
                Name = "result",
                ToolId = "linear_algebra",
                Operation = "scale_vector",
                Kind = CalculationResultKind.VECTOR,
                RowCount = 2,
                ColumnCount = 1,
            }));

            Assert.That(reader.Header.Id, Is.EqualTo("r1"));
            Assert.That(reader.Header.Tool, Is.EqualTo("linear_algebra"));
            Assert.That(reader.Header.Digits, Is.EqualTo(15));
            Assert.That(reader.Header.Condition, Is.EqualTo("not a = 0"));
            Assert.That(reader.Header.Verification, Is.EqualTo(SymbolicVerification.PASSED));
            Assert.That(reader.Header.Created, Is.EqualTo(DateTimeOffset.UtcNow).Within(TimeSpan.FromMinutes(5)));
            Assert.That(rows.Select(row => row.Exact!.Single()), Is.EqualTo(new[] { "sqrt(2)", "1/3" }));
            Assert.That(Directory.Exists(WorkspaceBehaviour.GetChatDirectory(chat.WorkspaceId, chat.ChatId)), Is.False, "Only storing a chat creates its folder.");
        }
    }

    [Test]
    public Task AResultWhichFailedItsCheckIsAMistakeOfTheCaller() => Assert.ThatAsync(() => StoreOf(CreateChat()).StoreAsync(NewResult() with { Verification = SymbolicVerification.FAILED }, CancellationToken.None), Throws.InvalidOperationException);

    [Test]
    public async Task ATableComesBackByItsReference()
    {
        var chat = CreateChat();

        var result = (await StoreOf(chat).StoreAsync(NewTable(2, [["1", "+0.5", ""], ["2", "-1e-3", null]]), CancellationToken.None)).Result!;

        await using var reader = await StoreOf(chat).OpenAsync(result, CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(new StoredCalculationResult
            {
                Id = "r1",
                ToolCallId = "call-1",
                Name = "schedule",
                ToolId = "finance",
                Operation = "amortize",
                Kind = CalculationResultKind.TABLE,
                RowCount = 2,
                ColumnCount = 3,
            }));

            Assert.That(result.DescriptionForModel, Is.EqualTo("r1 (table with 2 rows and 3 columns)"));
            Assert.That(reader.Header.TableColumns, Is.EqualTo(TABLE_COLUMNS));
            Assert.That(reader.Header.FullRowCount, Is.Null);
            Assert.That(rows.Select(row => row.Cells), Is.EqualTo(new List<string?>[] { ["1", "0.5", null], ["2", "-1e-3", null] }), "Every cell has the form in which TableCells reads it.");
        }
    }

    /// <summary>
    /// The person sees the first rows then, and learns how many there were.
    /// </summary>
    [TestCase(CalculationResultLimits.MAX_TABLE_ROWS, null)]
    [TestCase(CalculationResultLimits.MAX_TABLE_ROWS + 1, CalculationResultLimits.MAX_TABLE_ROWS + 1)]
    public void ATableWhichIsTooLongKeepsItsFirstRows(int rowCount, int? expectedFullRowCount)
    {
        var table = NewTable(rowCount, Enumerable.Range(1, rowCount).Select(number => new[] { number.ToString(CultureInfo.InvariantCulture), null, null }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.RowCount, Is.EqualTo(CalculationResultLimits.MAX_TABLE_ROWS));
            Assert.That(table.FullRowCount, Is.EqualTo(expectedFullRowCount));
            Assert.That(table.Rows.Count(), Is.EqualTo(CalculationResultLimits.MAX_TABLE_ROWS));
        }
    }

    [TestCase(CalculationResultLimits.MAX_TABLE_COLUMNS, NotStoredReason.NONE)]
    [TestCase(CalculationResultLimits.MAX_TABLE_COLUMNS + 1, NotStoredReason.TOO_MANY_COLUMNS)]
    public async Task ATableWithTooManyColumnsIsNotStored(int columnCount, NotStoredReason expected)
    {
        TableColumn[] columns = [..Enumerable.Range(1, columnCount).Select(number => new TableColumn($"Column {number}", TableColumnType.NUMBER))];
        string[] row = [..Enumerable.Repeat("1", columnCount)];

        var receipt = await StoreOf(CreateChat()).StoreAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", columns, 1, SymbolicVerification.PASSED, [row]), CancellationToken.None);

        Assert.That(receipt.Reason, Is.EqualTo(expected));
    }

    [Test]
    public void TheReasonNamesTheMostColumns() => Assert.That(NotStoredReason.TOO_MANY_COLUMNS.DescriptionForModel, Is.EqualTo("A stored table has at most 50 columns, and this one has more."));

    [TestCase("1,5", TestName = "Refuses to store a number nobody can read")]
    [TestCase("NaN", TestName = "Refuses to store what is no number")]
    public Task ACellWhichDoesNotFitItsColumnIsAMistakeOfTheCaller(string cell) => Assert.ThatAsync(() => StoreOf(CreateChat()).StoreAsync(NewTable(1, [["1", cell, null]]), CancellationToken.None), Throws.InvalidOperationException);

    [Test]
    public Task AStoredTableHasNoFormulas() => Assert.ThatAsync(() => StoreOf(CreateChat()).StoreAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", [new("Sum", TableColumnType.FORMULA)], 1, SymbolicVerification.PASSED, [["=A1"]]), CancellationToken.None), Throws.InvalidOperationException);

    [Test]
    public async Task EveryResultGetsANumberOfItsOwn()
    {
        var chat = CreateChat();

        var first = await StoreAsync(chat);
        var second = await StoreAsync(chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Id, Is.EqualTo("r1"));
            Assert.That(second.Id, Is.EqualTo("r2"));
        }
    }

    [Test]
    public async Task ANumberIsNeverUsedAgain()
    {
        var chat = CreateChat();
        var answer = new ContentText { Text = "Done." };
        answer.KeepStoredResults([await StoreAsync(chat), await StoreAsync(chat)]);
        chat.Blocks.Add(new() { ContentType = ContentType.TEXT, Role = ChatRole.AI, Content = answer });

        chat.Remove(answer);
        ChatCalculationResults.DeleteStagedFiles(chat.ChatId, NullLogger.Instance);

        Assert.That((await StoreAsync(chat)).Id, Is.EqualTo("r3"), "A message may still name r1 or r2.");
    }

    /// <summary>
    /// Choosing another profile copies the thread, while the running answer still counts in the thread it began with.
    /// </summary>
    [Test]
    public async Task ACopyOfTheThreadWhichIsStillTheSameChatUsesNoNumberTwice()
    {
        var chat = CreateChat();
        var sameChat = chat with { SelectedProfile = Guid.NewGuid().ToString() };
        await StoreAsync(chat);

        Assert.That((await StoreAsync(sameChat)).Id, Is.EqualTo("r2"), "The counter of the copy does not know r1, but the files do.");
    }

    [Test]
    public async Task TheReferencesOfAChatCountWhenItsFilesAreGone()
    {
        var chat = CreateChat();
        chat.KeptCalculationResults = [new() { Id = "r7" }];

        Assert.That((await StoreAsync(chat)).Id, Is.EqualTo("r8"));
    }

    [Test]
    public async Task WhenNoNumberIsLeftNothingIsStored()
    {
        var chat = CreateChat();
        chat.KeptCalculationResults = [new() { Id = $"r{ulong.MaxValue}" }];

        Assert.That(await StoreOf(chat).StoreAsync(NewResult(), CancellationToken.None), Is.EqualTo(CalculationResultReceipt.NotStored(NotStoredReason.NOT_WRITABLE)));
    }

    [Test]
    public async Task ATooLargeResultIsNotStored()
    {
        var chat = CreateChat();
        var row = new CalculationResultRow { Exact = [new string('1', 2_000)] };

        var receipt = await StoreOf(chat, maxFileBytes: 1_000_000).StoreAsync(NewResult() with { RowCount = 600, Rows = Enumerable.Repeat(row, 600) }, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(receipt, Is.EqualTo(CalculationResultReceipt.NotStored(NotStoredReason.TOO_LARGE)));
            Assert.That((await StoreAsync(chat)).Id, Is.EqualTo("r2"));
        }
    }

    /// <summary>
    /// The results count wherever they lie, and none of them goes to make room for a new one.
    /// </summary>
    [Test]
    public async Task ResultsOfAChatWithoutRoomAreNotStored()
    {
        var chat = CreateChat();
        chat.Blocks.Add(new()
        {
            Role = ChatRole.AI,
            ContentType = ContentType.TEXT,
            Content = new ContentText { Text = "The result is r1.", StoredResults = [await StoreAsync(chat)] },
        });

        Assert.That(await WorkspaceBehaviour.StoreChatAsync(chat), Is.True, "The chat could not be stored.");
        await StoreAsync(chat);

        var files = Directory.GetFiles(this.dataDirectory, "r?.json", SearchOption.AllDirectories);

        // The files differ by a few characters, since the time of creation loses the zeros at its end:
        const int TOLERANCE = 20;
        var size = files.Sum(path => new FileInfo(path).Length);
        var refused = await StoreOf(chat, maxBytesPerPlace: size * 3 / 2 - TOLERANCE).StoreAsync(NewResult(), CancellationToken.None);
        var taken = await StoreOf(chat, maxBytesPerPlace: size * 3 / 2 + TOLERANCE).StoreAsync(NewResult(), CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(files.Select(Path.GetDirectoryName).Distinct().Count(), Is.EqualTo(2), "One result lies with the chat, the other one still waits.");
            Assert.That(refused, Is.EqualTo(CalculationResultReceipt.NotStored(NotStoredReason.NO_ROOM_LEFT)));
            Assert.That(taken.Result?.Id, Is.EqualTo("r4"));
            Assert.That(files, Is.All.Exist);
        }
    }

    [Test]
    public async Task AChatWithMoreThanItMayHoldTakesNothing()
    {
        var chat = CreateChat();
        await StoreAsync(chat);

        Assert.That((await StoreOf(chat, maxBytesPerPlace: 10).StoreAsync(NewResult(), CancellationToken.None)).Reason, Is.EqualTo(NotStoredReason.NO_ROOM_LEFT));
    }

    [Test]
    public async Task AFolderWhichCannotBeWrittenLosesOnlyTheReference()
    {
        var chat = CreateChat();

        // A file lies where the folder should be:
        await File.WriteAllTextAsync(Path.Join(this.dataDirectory, "tmp"), string.Empty);

        Assert.That(await StoreOf(chat).StoreAsync(NewResult(), CancellationToken.None), Is.EqualTo(CalculationResultReceipt.NotStored(NotStoredReason.NOT_WRITABLE)));
    }

    [Test]
    public async Task AMissingFileIsNamedAsSuch()
    {
        var chat = CreateChat();
        var result = await StoreAsync(chat);
        ChatCalculationResults.DeleteStagedFiles(chat.ChatId, NullLogger.Instance);

        await AssertRefusedAsync(chat, result, CalculationResultIssue.MISSING);
    }

    [Test]
    public async Task AFileWhichHoldsAnotherResultThanItsReferenceSaysIsRefused()
    {
        var chat = CreateChat();
        var result = await StoreAsync(chat);

        await AssertRefusedAsync(chat, result with { RowCount = 3 }, CalculationResultIssue.UNREADABLE);
    }

    [Test]
    public Task AnIdWhichIsNoneNeverLeadsToAFile() => AssertRefusedAsync(CreateChat(), new() { Id = "../../settings" }, CalculationResultIssue.MISSING);

    [Test]
    public void OnlyTheChatPageKeepsResults()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatCalculationResults.For(new() { RuntimeComponent = AIStudio.Tools.Components.CHAT }), Is.Not.Null);
            Assert.That(ChatCalculationResults.For(new() { RuntimeComponent = AIStudio.Tools.Components.TRANSLATION_ASSISTANT }), Is.Null);
            Assert.That(ChatCalculationResults.For(new()), Is.Null);
        }
    }

    private static ChatThread CreateChat() => new() { ChatId = Guid.NewGuid(), RuntimeComponent = AIStudio.Tools.Components.CHAT };

    private static CalculationResultStore StoreOf(ChatThread chat, long maxFileBytes = CalculationResultLimits.MAX_FILE_BYTES, long maxBytesPerPlace = CalculationResultLimits.MAX_BYTES_PER_PLACE) => new(ChatCalculationResults.For(chat)!, NullLogger.Instance, maxFileBytes, maxBytesPerPlace);

    private static async Task<StoredCalculationResult> StoreAsync(ChatThread chat) => (await StoreOf(chat).StoreAsync(NewResult(), CancellationToken.None)).Result!;

    private static NewCalculationResult NewResult() => new("call-1", "linear_algebra", "scale_vector", "result", CalculationResultKind.VECTOR, 2, 1, 15, "not a = 0", SymbolicVerification.PASSED,
    [
        new() { Exact = ["sqrt(2)"], Decimals = ["1.41421356237310"] },
        new() { Exact = ["1/3"], Decimals = ["0.333333333333333"] },
    ]);

    private static NewCalculationResult NewTable(int rowCount, IEnumerable<IReadOnlyList<string?>> rows) => NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", TABLE_COLUMNS, rowCount, SymbolicVerification.PASSED, rows);

    private static async Task AssertRefusedAsync(ChatThread chat, StoredCalculationResult result, CalculationResultIssue issue)
    {
        var exception = await Assert.ThrowsAsync<CalculationResultException>(() => StoreOf(chat).OpenAsync(result, CancellationToken.None));
        Assert.That(exception?.Issue, Is.EqualTo(issue));
    }
}