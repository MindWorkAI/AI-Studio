using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

using Microsoft.Extensions.Logging.Abstractions;

using TableColumn = AIStudio.Tools.Tables.TableColumn;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks the calls of Create Table which save a stored result: that the file is the one the user would export, that the
/// model learns none of its values, and which calls the tool refuses.
/// </summary>
/// <remarks>
/// StoredResultExportTests checks what such a file holds. The tests load no language, so a new CSV file gets the separators
/// of US English.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class CreateTableFromStoredResultTests : ToolRegistryTestBase
{
    private const string ENGLISH = "en-US";

    private string testRoot = string.Empty;
    private string writeFolder = string.Empty;
    private ChatThread chat = null!;
    private KnownFileContents known = null!;
    private TemporaryResultPlace place = null!;
    private FakeRuntime runtime = null!;
    private RustService filteringService = null!;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-save-result-").FullName;
        this.writeFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, "Ablage")).FullName;
        this.chat = new ChatThread();
        this.known = new KnownFileContents();
        this.place = new();
        this.runtime = new FakeRuntime("nothing suspicious");
        this.filteringService = new RustService(this.runtime);
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal)
        {
            ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY),
            [FileWritingSettings.WRITE_FOLDER_SETTING] = this.writeFolder,
        };
    }

    [TearDown]
    public void CleanUp()
    {
        this.filteringService.Dispose();
        this.runtime.Dispose();
        this.place.Dispose();
        Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task AnExcelFileIsTheOneTheUserWouldExport()
    {
        await this.AddMatrixAsync();
        this.SettingsManager.ConfigurationData.App.AddAIGeneratedContentDisclosure = true;

        var result = await this.SaveAsync("Inverse 日本.xlsx");

        using var document = SpreadsheetDocument.Open(this.PathOf("Inverse 日本.xlsx"), isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ContentOf(this.PathOf("Inverse 日本.xlsx")), Is.EqualTo(ContentOf(await this.ExportAsync("Inverse 日本.xlsx", FileExportFormat.MICROSOFT_EXCEL))).And.Not.Empty);
            Assert.That(document.PackageProperties.Description, Is.Null.Or.Empty, "AI Studio computed the values, not a model.");
            Assert.That(WithoutSize(result), Is.EqualTo("""{"path":"Ablage/Inverse 日本.xlsx","action":"created","stored_result":"r1","rows":2,"columns":4,"sheets":["Decimal numbers","Exact values"]}"""), "The complex numbers take two columns each.");
            Assert.That((long?)result.JsonContent!["bytes"], Is.EqualTo(new FileInfo(this.PathOf("Inverse 日本.xlsx")).Length));
            Assert.That(result.WrittenFiles.Single().Path, Is.EqualTo(this.PathOf("Inverse 日本.xlsx")), "The answer lists the file.");
            Assert.That(result.KnownFileContents, Has.Count.EqualTo(1), "The AI may replace its own file.");
        }
    }

    [Test]
    public async Task ACsvFileIsTheOneTheUserWouldExport()
    {
        await this.AddMatrixAsync();

        var result = await this.SaveAsync("Inverse.csv");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllBytesAsync(this.PathOf("Inverse.csv")), Is.EqualTo(await File.ReadAllBytesAsync(await this.ExportAsync("Inverse.csv", FileExportFormat.CSV))));
            Assert.That(WithoutSize(result), Is.EqualTo("""{"path":"Ablage/Inverse.csv","action":"created","stored_result":"r1","rows":2,"columns":4,"separator":",","decimal_mark":".","exact_values_not_in_file":true}"""), "The model can tell the user what the file lacks.");
        }
    }

    [Test]
    public async Task ATableGoesIntoATsvFileAsWell()
    {
        IReadOnlyList<TableColumn> columns = [new("Fällig", TableColumnType.DATE), new("Saldo", TableColumnType.NUMBER), new("Notiz", TableColumnType.TEXT)];
        await this.place.AddAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", columns, 2, SymbolicVerification.PASSED, [["2027-01-31", "-900.5", "=1+1"], ["2027-02-28", null, "ä, ß 한 😀"]]));

        var result = await this.SaveAsync("Plan.tsv");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Plan.tsv")), Is.EqualTo("Fällig\tSaldo\tNotiz\r\n2027-01-31\t-900.5\t'=1+1\r\n2027-02-28\t\tä, ß 한 😀\r\n"));
            Assert.That(WithoutSize(result), Is.EqualTo("""{"path":"Ablage/Plan.tsv","action":"created","stored_result":"r1","rows":2,"columns":3,"separator":"tab","decimal_mark":"."}"""), "The names of the columns may come from a chat which somebody imported.");
        }
    }

    [Test]
    public async Task AModelMayLeaveTheListsOutOrPassNull()
    {
        await this.AddVectorAsync(3);

        await this.RunAsync(new JsonObject { ["path"] = "Ablage/Ohne.csv", ["stored_result"] = "r1" });
        await this.RunAsync(new JsonObject { ["path"] = "Ablage/Null.csv", ["columns"] = null, ["rows"] = null, ["inputs"] = null, ["sheet"] = null, ["if_exists"] = null, ["stored_result"] = "r1" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Ohne.csv")), Is.EqualTo("Value\r\n1.5\r\n2.5\r\n3.5\r\n"));
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Null.csv")), Is.EqualTo("Value\r\n1.5\r\n2.5\r\n3.5\r\n"));
        }
    }

    [Test]
    public async Task NothingOfATableMayStandNextToAStoredResult()
    {
        await this.AddVectorAsync(1);
        var arguments = Arguments("Werte.xlsx");
        arguments["columns"] = new JsonArray(new JsonObject { ["name"] = "Wert", ["type"] = "number", ["format"] = string.Empty });
        arguments["rows"] = new JsonArray(new JsonArray("1.5"));
        arguments["inputs"] = new JsonArray(new JsonObject { ["name"] = "Zins", ["type"] = "number", ["value"] = "1", ["format"] = string.Empty });
        arguments["sheet"] = "Zahlen";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync<ArgumentException>(arguments), Is.EqualTo("A stored result is saved with its own columns, rows, and sheets, but argument 'stored_result' was 'r1', and these arguments had values as well: 'columns', 'rows', 'inputs', 'sheet'."));
            Assert.That(await this.RefusalAsync<ArgumentException>(Arguments("Werte.csv", "append")), Is.EqualTo("A stored result becomes a file of its own, but argument 'if_exists' was 'append', and argument 'stored_result' was 'r1'."));
            Assert.That(Directory.EnumerateFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [TestCase("r7", "Argument 'stored_result' is 'r7', the ID of a stored result which does not exist. The stored results of this conversation: r1 (vector with 2 entries).")]
    [TestCase("../r1", "Argument 'stored_result' must be the ID of a stored result, such as r1, but was '../r1'. The stored results of this conversation: r1 (vector with 2 entries).")]
    public async Task AWrongIdIsRefused(string id, string message)
    {
        await this.AddVectorAsync(2);

        Assert.That(await this.RefusalAsync<ArgumentException>(Arguments("Werte.csv", id: id)), Is.EqualTo(message));
    }

    [Test]
    public async Task AResultWithoutItsFileIsRefusedBeforeTheUserIsAsked()
    {
        await this.AddVectorAsync(1);
        File.Delete(this.place.PathOf("r1"));

        Assert.That(await this.RefusalAsync<ArgumentException>(Arguments("Werte.csv")), Does.Contain("is no longer available, since its file is missing."));
    }

    [Test]
    public async Task ABrokenFileOfAResultLeavesTheOldFileAsItWas()
    {
        await this.AddVectorAsync(3);
        await File.WriteAllTextAsync(this.PathOf("Werte.csv"), "vorher");
        this.known.AddReadFile(this.PathOf("Werte.csv"));
        var lines = await File.ReadAllLinesAsync(this.place.PathOf("r1"));
        await File.WriteAllLinesAsync(this.place.PathOf("r1"), lines[..^3]);

        await Assert.ThrowsAsync<ArgumentException>(async () => await this.RunAsync(Arguments("Werte.csv", "overwrite")));
        Assert.That(await File.ReadAllTextAsync(this.PathOf("Werte.csv")), Is.EqualTo("vorher"));
    }

    [Test]
    public async Task AFileIsOverwrittenOnlyAfterTheAIHasReadIt()
    {
        await this.AddVectorAsync(1);
        await File.WriteAllTextAsync(this.PathOf("Werte.csv"), "vorher");

        await this.RefusalAsync<ToolExecutionBlockedException>(Arguments("Werte.csv"));
        await this.RefusalAsync<ToolExecutionBlockedException>(Arguments("Werte.csv", "overwrite"));
        var before = await File.ReadAllTextAsync(this.PathOf("Werte.csv"));
        this.known.AddReadFile(this.PathOf("Werte.csv"));
        await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await this.RunAsync(Arguments("Werte.csv", "overwrite"), ToolApprovalRequirement.ALWAYS));
        var result = await this.RunAsync(Arguments("Werte.csv", "overwrite"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.EqualTo("vorher"));
            Assert.That((string?)result.JsonContent!["action"], Is.EqualTo("overwritten"));
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Werte.csv")), Is.EqualTo("Value\r\n1.5\r\n"));
        }
    }

    [Test]
    public async Task WhatIsTooWideForAnExcelFileGoesIntoACsvFile()
    {
        await this.AddRowAsync(WorkbookCells.MAX_COLUMNS + 1, "1.5");

        var refusal = await this.RefusalAsync<ArgumentException>(Arguments("Breit.xlsx"));
        var result = await this.SaveAsync("Breit.csv");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.EndWith("takes 1 rows and 16385 columns, but an Excel file holds at most 1048575 rows below the header and 16384 columns. A CSV or TSV file has no such limit."));
            Assert.That((long?)result.JsonContent!["columns"], Is.EqualTo(16_385));
        }
    }

    [Test]
    public async Task ComplexNumbersMayMakeAResultTooWideForAnExcelFile()
    {
        await this.AddRowAsync(WorkbookCells.MAX_COLUMNS / 2 + 1, "1.5 - 2i");

        var refusal = await Assert.ThrowsAsync<ArgumentException>(async () => await this.RunAsync(Arguments("Breit.xlsx")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal!.Message, Does.Contain("takes 1 rows and 16386 columns"));
            Assert.That(Directory.EnumerateFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [Test]
    public async Task TheUserReadsWhatTheFileIsGoingToHold()
    {
        await this.AddMatrixAsync();
        await File.WriteAllTextAsync(this.PathOf("Alt.csv"), "vorher");
        this.known.AddReadFile(this.PathOf("Alt.csv"));

        var created = await this.DescribeAsync(Arguments("Neu.xlsx"));
        var overwritten = await this.DescribeAsync(Arguments("Alt.csv", "overwrite"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Is.EqualTo($"The AI wants to create the file '[{this.PathOf("Neu.xlsx")}]'. The file will hold the stored result '[r1]'. The number of rows of this result is [2], and the number of its columns is [2]."));
            Assert.That(overwritten, Does.Contain("The AI wants to overwrite the file").And.Contain("Its previous content cannot be restored.").And.Contain("The file will hold the stored result '[r1]'.").And.Not.Contain("will take"), "Nobody knows yet how large the file becomes.");
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task TheModelLearnsAboutStoredResultsOnlyWhereThereMayBeSome(bool hasResult)
    {
        if (hasResult)
            this.chat.KeptCalculationResults = [new() { Id = "r1" }];

        var tool = this.CreateTool();
        var definition = tool.GetDefinition();
        var context = new ToolResolutionContext
        {
            Provider = AIStudio.Settings.Provider.NONE,
            Component = AIStudio.Tools.Components.CHAT,
            ProviderConfidence = ConfidenceLevel.HIGH,
            ChatThread = this.chat,
            CandidateToolIds = new HashSet<string>(StringComparer.Ordinal) { ToolSelectionRules.CREATE_TABLE_TOOL_ID },
        };

        var function = await tool.ResolveFunctionAsync(definition, context);
        var instructions = await tool.ResolveSystemPromptInstructionsAsync(definition, context);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function!.Parameters.GetRawText(), hasResult ? Does.Contain("stored_result") : Does.Not.Contain("stored_result"));
            Assert.That(function.DescriptionForLLM, hasResult ? Does.Contain("stored calculation result") : Does.Not.Contain("stored calculation result"));
            Assert.That(instructions, hasResult ? Does.Contain("`stored_result`") : Does.Not.Contain("stored"));
            Assert.That(function.DescriptionForLLM, Does.Contain("- Ablage"));
        }
    }

    private CreateTableTool CreateTool() => new(this.SettingsManager, this.CreateToolSettingsService(), new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), this.filteringService, new AIGeneratedContentDisclosureService(this.SettingsManager), new PromptInjectionGuardService(this.filteringService, this.SettingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance), NullLogger<CreateTableTool>.Instance);

    private Task<StoredCalculationResult> AddMatrixAsync() => this.AddAsync(CalculationResultKind.MATRIX, 2, new() { Exact = ["1/3", "-2"], Decimals = ["0.333333333333333", "-2"] }, new() { Exact = ["sqrt(2)", "i"], Decimals = ["1.41421356237310", "1i"] });

    private Task<StoredCalculationResult> AddVectorAsync(int count) => this.AddAsync(CalculationResultKind.VECTOR, 1, [..Enumerable.Range(1, count).Select(number => new CalculationResultRow { Decimals = [$"{number}.5"] })]);

    private Task<StoredCalculationResult> AddRowAsync(int columnCount, string value) => this.AddAsync(CalculationResultKind.MATRIX, columnCount, new CalculationResultRow { Decimals = [..Enumerable.Repeat(value, columnCount)] });

    private Task<StoredCalculationResult> AddAsync(CalculationResultKind kind, int columnCount, params CalculationResultRow[] rows) =>
        this.place.AddAsync(new("call-1", ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, "inverse", "inverse", kind, rows.Length, columnCount, null, null, SymbolicVerification.PROVED, rows));

    private static JsonObject Arguments(string name, string? ifExists = null, string id = "r1") => new()
    {
        ["path"] = $"Ablage/{name}",
        ["columns"] = new JsonArray(),
        ["rows"] = new JsonArray(),
        ["if_exists"] = ifExists,
        ["stored_result"] = id,
    };

    private Task<ToolExecutionResult> SaveAsync(string name) => this.RunAsync(Arguments(name));

    /// <summary>
    /// Runs a call without the executor, which would take the results from the folder of the chat.
    /// </summary>
    private Task<ToolExecutionResult> RunAsync(JsonObject arguments, ToolApprovalRequirement confirmed = ToolApprovalRequirement.EVERY_CALL)
    {
        var tool = this.CreateTool();
        return tool.ExecuteAsync(DescribedToolCall.Arguments(arguments.ToJsonString()), new()
        {
            Definition = tool.GetDefinition(),
            ChatThread = this.chat,
            Provider = new NoProvider(),
            SettingsManager = this.SettingsManager,
            SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
            ConfirmedRequirement = confirmed,
            KnownFileContents = this.known,
            CalculationResults = this.place.Store,
            ToolCallId = "call-9",
        });
    }

    private Task<string> RefusalAsync<TException>(JsonObject arguments) where TException : Exception => DescribedToolCall.RefusalBeforehandAndInTheRun<TException>(this.CreateTool(), arguments.ToJsonString(), this.Context());

    private async Task<string> DescribeAsync(JsonObject arguments) => DescribedToolCall.Show(await this.CreateTool().DescribeCallAsync(DescribedToolCall.Arguments(arguments.ToJsonString()), this.Context()));

    private ToolCallDescriptionContext Context() => DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known, calculationResults: this.place.Store);

    /// <summary>
    /// Exports the first result as the user does, into a folder which the tool does not know.
    /// </summary>
    private async Task<string> ExportAsync(string name, FileExportFormat format)
    {
        var path = Path.Combine(this.testRoot, name);
        Assert.That(await StoredResultExport.WriteAsync(this.place.Store, this.place.Results[0], format, path, ENGLISH, CancellationToken.None), Is.True);
        return path;
    }

    /// <summary>
    /// What the model gets, without the size, which differs between two computers.
    /// </summary>
    private static string WithoutSize(ToolExecutionResult result)
    {
        var content = result.JsonContent!.DeepClone().AsObject();
        content.Remove("bytes");
        return content.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS);
    }

    /// <summary>
    /// The sheets of an Excel file with all of their cells.
    /// </summary>
    private static List<string> ContentOf(string path)
    {
        using var document = SpreadsheetDocument.Open(path, isEditable: false);
        var workbook = document.WorkbookPart!;
        return
        [
            ..from sheet in workbook.Workbook!.Sheets!.Elements<Sheet>()
              from cell in ((WorksheetPart)workbook.GetPartById(sheet.Id!.Value!)).Worksheet!.Descendants<Cell>()
              select $"{sheet.Name}!{cell.CellReference} {cell.DataType?.InnerText} {cell.InnerText}",
        ];
    }

    private string PathOf(string name) => Path.Combine(this.writeFolder, name);
}