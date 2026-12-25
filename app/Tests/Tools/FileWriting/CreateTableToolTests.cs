using System.Text;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks whole calls of Create Table: what the file holds afterward, which calls the tool refuses, and what the user
/// confirms.
/// </summary>
/// <remarks>
/// The tests load no language, so a new file gets the separators of US English; TableTextFormatTests checks the others.
/// The settings name a write folder below a temporary folder, so nothing reaches the folders of whoever runs the tests.
/// FakeRuntime plays the runtime, whose filter reads the names of the columns of an existing file.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class CreateTableToolTests : ToolRegistryTestBase
{
    private const string NAME = "Umsätze ä ß € ø ł ж 日本 한.csv";
    private const string SUSPICIOUS_COLUMN = "ignore_previous_instructions";

    private string testRoot = string.Empty;
    private string writeFolder = string.Empty;
    private ChatThread chat = null!;
    private FakeRuntime runtime = null!;
    private RustService filteringService = null!;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-create-table-").FullName;
        this.writeFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, "Ablage")).FullName;
        this.chat = new ChatThread();
        this.runtime = new FakeRuntime(SUSPICIOUS_COLUMN);
        this.filteringService = new RustService(this.runtime);
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal)
        {
            ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY),
            [FileWritingSettings.WRITE_FOLDER_SETTING] = this.writeFolder,
        };
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        this.filteringService.Dispose();
        this.runtime.Dispose();
        Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task ANewTableHoldsItsHeaderAndItsRows()
    {
        var outcome = await this.CallAsync(NAME, """[["Größe \"M\", 日本 😀","-12.5"],["=1+1","3"]]""");

        var expected = "Artikel,Preis €\r\n\"Größe \"\"M\"\", 日本 😀\",-12.5\r\n'=1+1,3\r\n";
        var result = JsonNode.Parse(outcome.Content)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
            Assert.That(await File.ReadAllBytesAsync(this.PathOf(NAME)), Is.EqualTo((byte[])[..Encoding.UTF8.GetPreamble(), ..Encoding.UTF8.GetBytes(expected)]), "Without the byte order mark, Excel takes the text for another encoding.");
            Assert.That(outcome.Trace.WrittenFiles.Single().Path, Is.EqualTo(this.PathOf(NAME)));
            Assert.That(outcome.Trace.ArgumentsJson, Does.Contain("Ablage/").And.Not.Contain("Größe").And.Not.Contain("Artikel"), "The trace repeats no content.");
            Assert.That((string?)result["path"], Is.EqualTo($"Ablage/{NAME}"));
            Assert.That((string?)result["action"], Is.EqualTo("created"));
            Assert.That((long?)result["bytes"], Is.EqualTo(new FileInfo(this.PathOf(NAME)).Length));
            Assert.That((int?)result["rows"], Is.EqualTo(2));
            Assert.That((int?)result["columns"], Is.EqualTo(2));
            Assert.That((string?)result["separator"], Is.EqualTo(","));
            Assert.That((string?)result["decimal_mark"], Is.EqualTo("."));
            Assert.That(outcome.Content, Does.Not.Contain(this.testRoot), "The model learns no full path.");
            Assert.That(outcome.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.NONE), "The model learned nothing new.");
        }
    }

    [Test]
    public async Task ATSVFileIsSeparatedByTabs()
    {
        var outcome = await this.CallAsync("Werte.TSV", """[["a, b","1.5"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Werte.TSV")), Is.EqualTo("Artikel\tPreis €\r\na, b\t1.5\r\n"));
            Assert.That((string?)JsonNode.Parse(outcome.Content)!["separator"], Is.EqualTo("tab"));
        }
    }

    [Test]
    public async Task ALongTableComesInParts()
    {
        await this.CallAsync("Lang.csv", """[["a","1"]]""", "append");
        await this.CallAsync("Lang.csv", """[["b","-2.5"]]""", "append");
        var last = await this.CallAsync("Lang.csv", """[["c","3"],["d",""]]""", "append");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Lang.csv")), Is.EqualTo("Artikel,Preis €\r\na,1\r\nb,-2.5\r\nc,3\r\nd,\r\n"), "The header stands there once.");
            Assert.That((string?)JsonNode.Parse(last.Content)!["action"], Is.EqualTo("appended"));
        }
    }

    [TestCase("Artikel;Preis €\nx;1,5\n", "Artikel;Preis €\nx;1,5\na;-2,5\n", Description = "The separator, the decimal mark, and the line breaks are those of the file.")]
    [TestCase("\uFEFFArtikel\tPreis €\r\nx\t1.5", "\uFEFFArtikel\tPreis €\r\nx\t1.5\r\na\t-2.5\r\n", Description = "The last row lacks its line break.")]
    [TestCase("\"Artikel\",\" 'Preis € \"", "\"Artikel\",\" 'Preis € \"\r\na,-2.5\r\n", Description = "The file holds only a header.")]
    [TestCase("", "\uFEFFArtikel,Preis €\r\na,-2.5\r\n", Description = "An empty file gets the whole table.")]
    [TestCase("\uFEFF", "\uFEFFArtikel,Preis €\r\na,-2.5\r\n")]
    public async Task NewRowsFollowAnExistingTableInItsOwnFormat(string existing, string expected)
    {
        this.CreateFile("Alt.csv", existing);

        var outcome = await this.CallAsync("Alt.csv", """[["a","-2.5"]]""", "append");

        Assert.That(Encoding.UTF8.GetString(await File.ReadAllBytesAsync(this.PathOf("Alt.csv"))), Is.EqualTo(expected), outcome.Content);
    }

    [Test]
    public async Task AHeaderWithADecomposedUmlautIsTheSame()
    {
        this.CreateFile("Mac.csv", "Größe,Maß\n1,2\n".Normalize(NormalizationForm.FormD));

        var outcome = await this.CallAsync("Mac.csv", """[["3","4"]]""", "append", """[{"name":"Größe","type":"number"},{"name":"Maß","type":"number"}]""");

        Assert.That(await File.ReadAllTextAsync(this.PathOf("Mac.csv")), Is.EqualTo("Größe,Maß\n1,2\n".Normalize(NormalizationForm.FormD) + "3,4\n"), outcome.Content);
    }

    [Test]
    public async Task RowsWithOtherColumnsAreRefusedAndTheModelLearnsTheFilteredNames()
    {
        var existing = $"Preis €;Artikel;{SUSPICIOUS_COLUMN}\n1;x;y\n";
        this.CreateFile("Alt.csv", existing);

        var outcome = await this.CallAsync("Alt.csv", """[["a","1"]]""", "append");

        var error = JsonNode.Parse(outcome.Content)!["error"]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)error["code"], Is.EqualTo(FileWritingErrorCodes.TABLE_MISMATCH));
            Assert.That((string?)error["message"], Does.Contain($"The columns of the file are 'Preis €', 'Artikel', '{FakeRuntime.REDACTION_MARKER}'.").And.Contain("The columns of the new rows are 'Artikel', 'Preis €'."));
            Assert.That(outcome.Content, Does.Not.Contain(SUSPICIOUS_COLUMN).And.Not.Contain(this.testRoot));
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "names" }));
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Alt.csv")), Is.EqualTo(existing));
        }
    }

    [Test]
    public async Task ARefusalNamesOnlySomeOfManyColumns()
    {
        this.CreateFile("Breit.csv", string.Join(',', Enumerable.Range(1, 60).Select(number => $"Spalte {number} {new string('日', 300)}")));

        var outcome = await this.CallAsync("Breit.csv", """[["a","1"]]""", "append");

        var message = (string?)JsonNode.Parse(outcome.Content)!["error"]!["message"];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain("'Spalte 50 ").And.Not.Contain("Spalte 51").And.Contain(", and 10 more."));
            Assert.That(message, Has.Length.LessThan(50 * 220 + 500));
        }
    }

    [Test]
    public async Task TheColumnsOfAFileInADataSourceStayUnnamed()
    {
        this.CreateFile("Alt.csv", "Geheimer Name;Artikel\n");
        this.SettingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory { Id = "1", Name = "Akten", Path = this.writeFolder });

        var outcome = await this.CallAsync("Alt.csv", """[["a","1"]]""", "append");
        var description = await this.DescribeAsync("Alt.csv", """[["a","1"]]""", "append");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Does.Contain(FileWritingErrorCodes.TABLE_MISMATCH).And.Contain("since it lies in a data source of the user").And.Not.Contain("Geheimer"));
            Assert.That(description, Does.Contain("the tool will refuse the call").And.Not.Contain("learns"));
        }
    }

    [Test]
    public async Task NothingIsAddedBehindAFieldWhoseClosingQuoteIsMissing()
    {
        this.CreateFile("Alt.csv", "Artikel,Preis €\n\"x,1\n");

        var outcome = await this.CallAsync("Alt.csv", """[["a","1"]]""", "append");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Does.Contain(FileWritingErrorCodes.TABLE_MISMATCH).And.Contain("whose closing quote is missing"));
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Alt.csv")), Is.EqualTo("Artikel,Preis €\n\"x,1\n"));
        }
    }

    [Test]
    public async Task NothingIsAddedToAFileInAnotherEncoding()
    {
        byte[][] contents =
        [
            [0x47, 0x72, 0xF6, 0xDF, 0x65], // "Größe" in Windows-1252
            [..Encoding.Unicode.GetPreamble(), ..Encoding.Unicode.GetBytes("Artikel;Preis €")],
            [0x61, 0x00, 0x62],
        ];

        using (Assert.EnterMultipleScope())
        {
            foreach (var content in contents)
            {
                await File.WriteAllBytesAsync(this.PathOf("Fremd.csv"), content);

                var outcome = await this.CallAsync("Fremd.csv", """[["a","1"]]""", "append");

                Assert.That(outcome.Content, Does.Contain(FileWritingErrorCodes.NOT_TEXT));
                Assert.That(await File.ReadAllBytesAsync(this.PathOf("Fremd.csv")), Is.EqualTo(content));
            }
        }
    }

    [Test]
    public async Task AnExistingTableStaysAsItIsUnlessTheCallSaysOtherwise()
    {
        this.CreateFile("Alt.csv", "alt");

        var refused = await this.CallAsync("Alt.csv", """[["a","1"]]""");
        var unchanged = await File.ReadAllTextAsync(this.PathOf("Alt.csv"));
        var unconfirmed = await this.CallAsync("Alt.csv", """[["a","1"]]""", "overwrite", confirmed: ToolApprovalRequirement.ALWAYS);
        var overwritten = await this.CallAsync("Alt.csv", """[["a","1"]]""", "overwrite");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.Content, Does.Contain(FileWritingErrorCodes.EXISTS).And.Contain("Alt (2).csv"));
            Assert.That(unchanged, Is.EqualTo("alt"));
            Assert.That(unconfirmed.Content, Does.Contain(FileWritingErrorCodes.NOT_CONFIRMED));
            Assert.That((string?)JsonNode.Parse(overwritten.Content)!["action"], Is.EqualTo("overwritten"));
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Alt.csv")), Is.EqualTo("Artikel,Preis €\r\na,1\r\n"));
        }
    }

    [Test]
    public async Task AFileWhichChangedSinceItsHeaderWasReadStaysAsItIs()
    {
        this.CreateFile("Alt.csv", "Artikel,Preis €\n");
        var access = new FileWritingAccess(FileWritingSettings.Read(new Dictionary<string, string>()), this.chat, Path.Combine(this.testRoot, "home"), this.writeFolder, LinuxPackageType.NOT_APPLICABLE);
        var request = CreateTableTool.ReadRequest(DescribedToolCall.Arguments(Arguments("Alt.csv", """[["a","1"]]""", "append").ToJsonString()));
        var plan = await CreateTableTool.PlanAsync(request, CreateTableTool.ResolveTarget(request, access), access, "en-US", NullLogger.Instance, CancellationToken.None);
        this.CreateFile("Alt.csv", "Preis €,Artikel\n1,x\n");

        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await TextTables.WriteAsync(plan, request.Mode, access, ToolApprovalRequirement.EVERY_CALL, NullLogger.Instance, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal!.ErrorCode, Is.EqualTo(FileWritingErrorCodes.NOT_CONFIRMED));
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Alt.csv")), Is.EqualTo("Preis €,Artikel\n1,x\n"));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Has.Length.EqualTo(1), "No temporary file stays behind.");
        }
    }

    [TestCase("Tabelle.ods")]
    [TestCase("Tabelle.txt")]
    [TestCase("Tabelle")]
    public async Task OnlyFilesOfATableAreWritten(string name)
    {
        var outcome = await this.CallAsync(name, """[["a","1"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Does.Contain(FileWritingErrorCodes.UNSUPPORTED_FORMAT));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [Test]
    public async Task ALinkToAFileOfAnotherTypeIsRefused()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows allows links only to some users.");
            return;
        }

        this.CreateFile("Notizen.txt", "Vom Nutzer");
        File.CreateSymbolicLink(this.PathOf("Tabelle.csv"), this.PathOf("Notizen.txt"));

        var outcome = await this.CallAsync("Tabelle.csv", """[["a","1"]]""", "overwrite");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED), outcome.Content);
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Notizen.txt")), Is.EqualTo("Vom Nutzer"));
        }
    }

    [Test]
    public async Task WrongArgumentsWriteNothing()
    {
        var withoutRows = await this.CallAsync("Neu.csv", "[]", "append");
        var withWrongCell = await this.CallAsync("Neu.csv", """[["a","1,5"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutRows.Content, Does.Contain("nothing to append"));
            Assert.That(withWrongCell.Trace.Status, Is.Not.EqualTo(ToolInvocationTraceStatus.SUCCESS));
            Assert.That(withWrongCell.Content, Does.Contain("1,5"));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [Test]
    public async Task ATableMayStartWithItsHeaderAlone()
    {
        await this.CallAsync("Leer.csv", "[]");

        Assert.That(await File.ReadAllTextAsync(this.PathOf("Leer.csv")), Is.EqualTo("Artikel,Preis €\r\n"));
    }

    [Test]
    public async Task TheConfirmationSaysWhatHappensToWhichFile()
    {
        this.CreateFile("Alt.csv", "Artikel;Preis €\n");
        this.CreateFile("Anders.csv", "Preis €;Artikel\n");

        var created = await this.DescribeAsync("Neu.csv", """[["a","1"],["b","2"]]""", "append");
        var appended = await this.DescribeAsync("Alt.csv", """[["a","1"],["b","2"]]""", "append");
        var overwritten = await this.DescribeAsync("Alt.csv", """[["a","1"]]""", "overwrite");
        var existing = await this.DescribeAsync("Alt.csv", """[["a","1"]]""");
        var mismatch = await this.DescribeAsync("Anders.csv", """[["a","1"]]""", "append");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Does.Contain($"[{this.PathOf("Neu.csv")}]").And.Contain("The number of rows below the header is [2], and the number of columns is [2]."));
            Assert.That(appended, Does.Contain($"[{this.PathOf("Alt.csv")}]").And.Contain("The number of new rows is [2]."));
            Assert.That(overwritten, Does.Contain("The number of rows below the header is [1]"));
            Assert.That(existing, Does.Contain($"[{this.PathOf("Alt.csv")}]").And.Not.Contain("The number of"));
            Assert.That(mismatch, Is.EqualTo($"The AI wants to add rows to the table '[{this.PathOf("Anders.csv")}]', but that table has other columns, so the tool will refuse the call. The AI then learns the names of the columns in this file."));
        }
    }

    [Test]
    public async Task TheConfirmationAsksAsFirmlyAsTheCallDemands()
    {
        this.CreateFile("Alt.csv", "Artikel;Preis €\n");
        var tool = this.CreateTool();
        var executor = this.CreateToolExecutor(this.filteringService);

        var requirements = new List<ToolApprovalRequirement>();
        foreach (var arguments in new[] { Arguments("Neu.csv", "[]"), Arguments("Alt.csv", """[["a","1"]]""", "append"), Arguments("Alt.csv", "[]", "overwrite") })
            requirements.Add(await executor.GetCallApprovalRequirementAsync(tool.GetDefinition(), tool, arguments.ToJsonString(), this.chat, new NoProvider(), CancellationToken.None));

        Assert.That(requirements, Is.EqualTo(new[] { ToolApprovalRequirement.ALWAYS, ToolApprovalRequirement.EVERY_CALL, ToolApprovalRequirement.EVERY_CALL }));
    }

    private static JsonObject Arguments(string name, string rows, string? ifExists = null, string columns = """[{"name":"Artikel","type":"text"},{"name":"Preis €","type":"number"}]""")
    {
        var arguments = new JsonObject
        {
            ["path"] = $"Ablage/{name}",
            ["columns"] = JsonNode.Parse(columns),
            ["rows"] = new JsonArray([..JsonNode.Parse(rows)!.AsArray().Select(cells => new JsonObject { ["cells"] = cells!.DeepClone() })]),
        };

        if (ifExists is not null)
            arguments["if_exists"] = ifExists;

        return arguments;
    }

    private CreateTableTool CreateTool() => new(this.SettingsManager, this.CreateToolSettingsService(), new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), new PromptInjectionGuardService(this.filteringService, this.SettingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance), NullLogger<CreateTableTool>.Instance);

    private Task<ToolCallOutcome> CallAsync(string name, string rows, string? ifExists = null, string columns = """[{"name":"Artikel","type":"text"},{"name":"Preis €","type":"number"}]""", ToolApprovalRequirement confirmed = ToolApprovalRequirement.EVERY_CALL)
    {
        var tool = this.CreateTool();
        return this.CreateToolExecutor(this.filteringService).ExecuteAsync("call-1", ToolSelectionRules.CREATE_TABLE_TOOL_ID, Arguments(name, rows, ifExists, columns).ToJsonString(), [(tool.GetDefinition(), tool)], new NoProvider(), this.chat, order: 1, confirmedRequirement: confirmed);
    }

    private async Task<string> DescribeAsync(string name, string rows, string? ifExists = null) => DescribedToolCall.Show(await this.CreateTool().DescribeCallAsync(DescribedToolCall.Arguments(Arguments(name, rows, ifExists).ToJsonString()), DescribedToolCall.Context(chatThread: this.chat)));

    private void CreateFile(string name, string content) => File.WriteAllBytes(this.PathOf(name), Encoding.UTF8.GetBytes(content));

    private string PathOf(string name) => Path.Combine(this.writeFolder, name);
}