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
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks whole calls of Create Table: what the file holds afterward, which calls the tool refuses, and what the user
/// confirms.
/// </summary>
/// <remarks>
/// The tests load no language, so a new file gets the separators of US English; TableTextFormatTests checks the others.
/// The settings name a write folder below a temporary folder, so nothing reaches the folders of whoever runs the tests.
/// FakeRuntime plays the runtime, whose filter reads the names of the columns of an existing file, and which computes the
/// formulas; the tests spell out what it computed.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class CreateTableToolTests : ToolRegistryTestBase
{
    private const string NAME = "Umsätze ä ß € ø ł ж 日本 한.csv";
    private const string SUSPICIOUS_COLUMN = "ignore_previous_instructions";

    private const string SALES_COLUMNS = """[{"name":"Jahr","type":"text"},{"name":"Wert","type":"number"},{"name":"Urteil","type":"formula"}]""";
    private const string SALES_ROWS = """[["2026","100",""],["=B2","=ROUND(B2*(1+zinssatz),2)","=IF(B3>B2,\"höher\",\"\")"]]""";
    private const string SALES_INPUTS = """[{"name":"Zinssatz","type":"number","value":"0.025"},{"name":"Alt","type":"number","value":"1"}]""";
    private const string SALES_RESULTS = """{"cell":{"row":3,"column":2},"formula":"ROUND(B2*(1+Zinssatz),2)","value":{"kind":"Number","number":102.5}},{"cell":{"row":3,"column":3},"formula":"IF(B3>B2,\"höher\",\"\")","value":{"kind":"Text","text":"höher"}}""";

    private static readonly string COMPUTED_SALES = Computed(SALES_RESULTS, "\"Zinssatz\",\"Alt\"");
    private static readonly string COMPUTED_SALES_WITHOUT_INPUTS = Computed(SALES_RESULTS);

    private string testRoot = string.Empty;
    private string writeFolder = string.Empty;
    private ChatThread chat = null!;
    private KnownFileContents known = null!;
    private FakeRuntime runtime = null!;
    private RustService filteringService = null!;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-create-table-").FullName;
        this.writeFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, "Ablage")).FullName;
        this.chat = new ChatThread();
        this.known = new KnownFileContents();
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
    public async Task TheExtensionDecidesAboutTheTabs()
    {
        var outcome = await this.CallAsync("Werte.TSV", """[["a, b","1.5"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Werte.TSV")), Is.EqualTo("Artikel\tPreis €\r\na, b\t1.5\r\n"));
            Assert.That((string?)JsonNode.Parse(outcome.Content)!["separator"], Is.EqualTo("tab"));
        }
    }

    [Test]
    public async Task ANumberWithoutQuotesReachesTheFileDigitByDigitAlsoAfterAnotherFolderWasChosen()
    {
        const string ROWS = """[["01.11.",5.80],["02.11.",-0.1234567890123456789]]""";
        var archive = Directory.CreateDirectory(Path.Combine(this.testRoot, "Archiv ä 日本")).FullName;
        var tool = this.CreateTool();
        var adjustment = await tool.GetCallAdjustmentAsync(DescribedToolCall.Arguments(Arguments("Neu.csv", ROWS).ToJsonString()), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known));

        var adjusted = await adjustment!.ApplyAsync(archive);
        var outcome = await this.CreateToolExecutor(this.filteringService).ExecuteAsync("call-1", ToolSelectionRules.CREATE_TABLE_TOOL_ID, adjusted.ArgumentsJson!, [(tool.GetDefinition(), tool)], new NoProvider(), this.chat, order: 1, confirmedRequirement: ToolApprovalRequirement.ALWAYS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
            Assert.That(await File.ReadAllTextAsync(Path.Combine(archive, "Neu.csv")), Is.EqualTo("Artikel,Preis €\r\n01.11.,5.80\r\n02.11.,-0.1234567890123456789\r\n"));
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
            Assert.That((string?)error["message"], Does.Contain($"The columns of the file are: 'Preis €', 'Artikel', '{FakeRuntime.REDACTION_MARKER}'.").And.Contain("The columns of the new rows are: 'Artikel', 'Preis €'."));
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
            Assert.That(message, Does.Contain("'Spalte 50 ").And.Not.Contain("Spalte 51").And.Contain("The file has 60 columns. The first ones are: "));
            Assert.That(message, Has.Length.LessThan(50 * 220 + 500));
        }
    }

    [Test]
    public async Task TheColumnsOfAFileInADataSourceStayUnnamed()
    {
        this.CreateFile("Alt.csv", "Geheimer Name;Artikel\n");
        this.SettingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory { Id = "1", Name = "Akten", Path = this.writeFolder });

        var outcome = await this.CallAsync("Alt.csv", """[["a","1"]]""", "append");
        var beforehand = await this.RefusalOfAsync("Alt.csv", """[["a","1"]]""", "append");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Does.Contain(FileWritingErrorCodes.TABLE_MISMATCH).And.Contain("since the file belongs to a data source").And.Not.Contain("Geheimer"));
            Assert.That(beforehand, Is.EqualTo((string?)JsonNode.Parse(outcome.Content)!["error"]!["message"]), "The AI learns nothing, so there is nothing to ask about.");
        }
    }

    [Test]
    public async Task TheColumnsOfATableOfTheAINeedNoConfirmation()
    {
        var written = await this.CallAsync("Eigene.csv", """[["a","1"]]""", columns: $$"""[{"name":"Name","type":"text"},{"name":"{{SUSPICIOUS_COLUMN}}","type":"text"}]""");
        this.chat.Blocks.Add(new ContentBlock
        {
            Role = ChatRole.AI,
            ContentType = ContentType.TEXT,
            Content = new ContentText { ToolInvocations = [written.Trace] },
        });

        var beforehand = await this.RefusalOfAsync("Eigene.csv", """[["a","1"]]""", "append");
        await File.AppendAllTextAsync(this.PathOf("Eigene.csv"), "Vom Nutzer,x\r\n");
        var changed = await this.DescribeAsync("Eigene.csv", """[["a","1"]]""", "append");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforehand, Does.Contain($"The columns of the file are: 'Name', '{FakeRuntime.REDACTION_MARKER}'."), "The AI wrote these names itself in this chat, but they pass the filter all the same.");
            Assert.That(changed, Does.Contain("The AI wants to learn the names of these columns"), "Since the user changed the file, the AI may not know the columns any more.");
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
        this.known.AddReadFile(this.PathOf("Alt.csv"));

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
        var plan = await CreateTableTool.PlanAsync(request, ComputedTable.WithoutFormulas(request.Table), CreateTableTool.ResolveTarget(request, access), access, "en-US", NullLogger.Instance, CancellationToken.None);
        this.CreateFile("Alt.csv", "Preis €,Artikel\n1,x\n");

        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await TextTables.WriteAsync(plan, request.Mode, access, ToolApprovalRequirement.EVERY_CALL, NullLogger.Instance, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal!.ErrorCode, Is.EqualTo(FileWritingErrorCodes.NOT_CONFIRMED));
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Alt.csv")), Is.EqualTo("Preis €,Artikel\n1,x\n"));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Has.Length.EqualTo(1), "No temporary file stays behind.");
        }
    }

    [Test]
    public async Task AnExcelFileHoldsTheTableInASheetNamedAfterIt()
    {
        var outcome = await this.CallAsync("Umsätze 日本.xlsx", """[["=1+1","-12.5"],["ä ß 한 😀","3"]]""");

        var result = JsonNode.Parse(outcome.Content)!;
        using var document = SpreadsheetDocument.Open(this.PathOf("Umsätze 日本.xlsx"), isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
            Assert.That(document.WorkbookPart!.Workbook!.Descendants<Sheet>().Single().Name?.Value, Is.EqualTo("Umsätze 日本"));
            Assert.That(document.WorkbookPart.WorksheetParts.Single().Worksheet!.Descendants<Cell>().Select(cell => cell.InnerText), Is.EqualTo(new[] { "Artikel", "Preis €", "=1+1", "-12.5", "ä ß 한 😀", "3" }));
            Assert.That(document.PackageProperties.Description, Is.Null.Or.Empty, "The notice is off by default.");
            Assert.That(outcome.Trace.WrittenFiles.Single().Path, Is.EqualTo(this.PathOf("Umsätze 日本.xlsx")));
            Assert.That((string?)result["action"], Is.EqualTo("created"));
            Assert.That((long?)result["bytes"], Is.EqualTo(new FileInfo(this.PathOf("Umsätze 日本.xlsx")).Length));
            Assert.That((int?)result["rows"], Is.EqualTo(2));
            Assert.That((int?)result["columns"], Is.EqualTo(2));
            Assert.That((string?)result["sheet"], Is.EqualTo("Umsätze 日本"));
            Assert.That(result["separator"], Is.Null);
        }
    }

    [Test]
    public async Task OnlyAnExcelFileCarriesTheNoticeAndOnlyInItsProperties()
    {
        this.SettingsManager.ConfigurationData.App.AddAIGeneratedContentDisclosure = true;

        await this.CallAsync("Neu.xlsx", """[["a","1"]]""", sheet: "Zahlen");
        await this.CallAsync("Neu.csv", """[["a","1"]]""");

        using var document = SpreadsheetDocument.Open(this.PathOf("Neu.xlsx"), isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.PackageProperties.Description, Does.Contain("artificial intelligence"));
            Assert.That(document.WorkbookPart!.Workbook!.Descendants<Sheet>().Single().Name?.Value, Is.EqualTo("Zahlen"));
            Assert.That(document.WorkbookPart.WorksheetParts.Single().Worksheet!.Descendants<Row>().Count(), Is.EqualTo(2), "The notice does not stand among the data.");
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Neu.csv")), Is.EqualTo("Artikel,Preis €\r\na,1\r\n"));
        }
    }

    [Test]
    public async Task AnExistingExcelFileIsReplacedOnlyOnRequest()
    {
        this.CreateFile("Alt.xlsx", "alt");
        this.known.AddReadFile(this.PathOf("Alt.xlsx"));

        var refused = await this.CallAsync("Alt.xlsx", """[["a","1"]]""");
        var unconfirmed = await this.CallAsync("Alt.xlsx", """[["a","1"]]""", "overwrite", confirmed: ToolApprovalRequirement.ALWAYS);
        var unchanged = await File.ReadAllTextAsync(this.PathOf("Alt.xlsx"));
        var overwritten = await this.CallAsync("Alt.xlsx", """[["a","1"]]""", "overwrite");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.Content, Does.Contain(FileWritingErrorCodes.EXISTS));
            Assert.That(unconfirmed.Content, Does.Contain(FileWritingErrorCodes.NOT_CONFIRMED));
            Assert.That(unchanged, Is.EqualTo("alt"));
            Assert.That((string?)JsonNode.Parse(overwritten.Content)!["action"], Is.EqualTo("overwritten"));
            Assert.That(() => SpreadsheetDocument.Open(this.PathOf("Alt.xlsx"), isEditable: false).Dispose(), Throws.Nothing);
        }
    }

    /// <remarks>
    /// The user changes a value and a formula in Excel, and asks for another column.
    /// </remarks>
    [TestCase("Alt.xlsx")]
    [TestCase("Alt.csv")]
    public async Task ATableTheAIHasNotReadAsItIsNowStaysAsItIs(string name)
    {
        await this.CallAsync(name, """[["a","1"]]""");
        this.known = new KnownFileContents();
        var before = await File.ReadAllBytesAsync(this.PathOf(name));

        var beforehand = await this.RefusalInBothAsync<ToolExecutionBlockedException>(Arguments(name, """[["a","2"]]""", "overwrite"));
        var refused = await this.CallAsync(name, """[["a","2"]]""", "overwrite");
        var unchanged = await File.ReadAllBytesAsync(this.PathOf(name));
        this.known.AddReadFile(this.PathOf(name));
        var overwritten = await this.CallAsync(name, """[["a","2"]]""", "overwrite");
        var overwrittenAgain = await this.CallAsync(name, """[["a","3"]]""", "overwrite");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforehand, Does.StartWith($"The AI has not read the file 'Ablage/{name}' as it is now"));
            Assert.That((string?)JsonNode.Parse(refused.Content)!["error"]!["code"], Is.EqualTo(FileWritingErrorCodes.NOT_READ));
            Assert.That(unchanged, Is.EqualTo(before));
            Assert.That((string?)JsonNode.Parse(overwritten.Content)!["action"], Is.EqualTo("overwritten"));
            Assert.That((string?)JsonNode.Parse(overwrittenAgain.Content)!["action"], Is.EqualTo("overwritten"), "Within one answer, the AI knows what it wrote.");
        }
    }

    [TestCase("Neu.xlsx", """[["a","1"]]""", "append", null, "Rows can be added only to a CSV or TSV file")]
    [TestCase("Neu.xlsx", """[["a","1234567890123456"]]""", null, null, "at most 15 digits")]
    [TestCase("Neu.xlsx", """[["a","1"]]""", null, "Q1/Q2", "The name of a sheet holds none of the characters")]
    [TestCase("Neu.xlsx", """[["a","1"]]""", null, "Ein Name, der für ein Blatt zu lang ist", "sheet")]
    [TestCase("Neu.csv", """[["a","1"]]""", null, "Zahlen", "Only an Excel file has a sheet with a name")]
    public async Task WhatAnExcelFileCannotDoIsRefused(string name, string rows, string? ifExists, string? sheet, string expectedText)
    {
        var outcome = await this.CallAsync(name, rows, ifExists, sheet: sheet);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.Not.EqualTo(ToolInvocationTraceStatus.SUCCESS));
            Assert.That(outcome.Content, Does.Contain(expectedText));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [Test]
    public async Task ATextFileKeepsTheDigitsAndDatesAnExcelFileCannot()
    {
        await this.CallAsync("Neu.csv", """[["1234567890123456","1899-12-31"]]""", columns: """[{"name":"Zahl","type":"number"},{"name":"Tag","type":"date"}]""");

        Assert.That(await File.ReadAllTextAsync(this.PathOf("Neu.csv")), Is.EqualTo("Zahl,Tag\r\n1234567890123456,1899-12-31\r\n"));
    }

    [Test]
    public async Task TheConfirmationOfAnExcelFileNamesItsRowsAndColumns()
    {
        this.CreateFile("Alt.xlsx", "alt");
        this.known.AddReadFile(this.PathOf("Alt.xlsx"));

        var created = await this.DescribeAsync("Neu.xlsx", """[["a","1"],["b","2"]]""");
        var overwritten = await this.DescribeAsync("Alt.xlsx", """[["a","1"]]""", "overwrite");
        var existing = await this.RefusalOfAsync("Alt.xlsx", """[["a","1"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Does.Contain($"The AI wants to create the file '[{this.PathOf("Neu.xlsx")}]'.").And.Contain("The number of rows below the header is [2], and the number of columns is [2]."));
            Assert.That(overwritten, Does.Contain("Its previous content cannot be restored.").And.Contain("The number of rows below the header is [1]"));
            Assert.That(existing, Does.Contain("Alt (2).xlsx"), "The model learns a free name without anybody being asked.");
        }
    }

    /// <remarks>
    /// The user asks for another column, and the tool writes the whole file anew.
    /// </remarks>
    [Test]
    public async Task WhoeverReplacesAnExcelFileLearnsWhatGetsLost()
    {
        const string WARNING = "Afterwards, the file will hold only the new table. Everything else in the file gets lost, such as other sheets, charts, and formatting.";
        this.CreateFile("Alt.xlsx", "alt");
        this.CreateFile("Alt.csv", "alt");
        this.known.AddReadFile(this.PathOf("Alt.xlsx"));
        this.known.AddReadFile(this.PathOf("Alt.csv"));

        var unreadable = await this.DescribeAsync("Alt.xlsx", """[["a","1"]]""", "overwrite");
        this.runtime.FormulaCounts = [3, 1_200, 0];
        var counted = await this.DescribeAsync("Alt.xlsx", """[["a","1"]]""", "overwrite");
        this.runtime.FormulaCounts = [3, null];
        var partlyCounted = await this.DescribeAsync("Alt.xlsx", """[["a","1"]]""", "overwrite");
        var created = await this.DescribeAsync("Neu.xlsx", """[["a","1"]]""");
        var textFile = await this.DescribeAsync("Alt.csv", """[["a","1"]]""", "overwrite");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unreadable, Does.Contain(WARNING).And.Not.Contain("The number of sheets"));
            Assert.That(counted, Does.Contain($"{WARNING} The number of sheets in the file is [3] now, and the number of its formulas is [{ToolCallValue.Of(1_203).Items[0]}]."));
            Assert.That(partlyCounted, Does.Contain($"{WARNING} The number of sheets in the file is [2] now.").And.Not.Contain("the number of its formulas"), "A number which leaves out a sheet would reassure the user for no reason.");
            Assert.That(created, Does.Not.Contain("gets lost"));
            Assert.That(textFile, Does.Not.Contain("gets lost"), "A text file holds nothing but its table.");
        }
    }

    [Test]
    public async Task TheAIReplacesItsOwnExcelFileWithoutThisWarningUntilSomebodyChangesTheFile()
    {
        this.runtime.FormulaCounts = [1];
        var written = await this.CallAsync("Neu.xlsx", """[["a","1"]]""");
        this.chat.Blocks.Add(new ContentBlock
        {
            ContentType = ContentType.TEXT,
            Role = ChatRole.AI,
            Content = new ContentText { ToolInvocations = [written.Trace] },
        });

        var own = await this.DescribeAsync("Neu.xlsx", """[["b","2"]]""", "overwrite");
        File.SetLastWriteTimeUtc(this.PathOf("Neu.xlsx"), new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
        this.known.AddReadFile(this.PathOf("Neu.xlsx"));
        var changed = await this.DescribeAsync("Neu.xlsx", """[["b","2"]]""", "overwrite");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(own, Does.Contain("The AI wants to overwrite the file").And.Not.Contain("gets lost"), "The AI wrote all of the file.");
            Assert.That(changed, Does.Contain("Everything else in the file gets lost").And.Contain("the number of its formulas is [1]"));
        }
    }

    [Test]
    public async Task AnExcelFileHoldsItsFormulasWithTheirResults()
    {
        this.runtime.ComputedFormulas = COMPUTED_SALES;

        var outcome = await this.CallAsync("Umsatz.xlsx", SALES_ROWS, columns: SALES_COLUMNS, inputs: SALES_INPUTS);

        var result = JsonNode.Parse(outcome.Content)!;
        using var document = SpreadsheetDocument.Open(this.PathOf("Umsatz.xlsx"), isEditable: false);
        var workbook = document.WorkbookPart!.Workbook!;
        var cells = ((WorksheetPart)document.WorkbookPart.GetPartById(workbook.Descendants<Sheet>().First().Id!.Value!)).Worksheet!.Descendants<Cell>().ToDictionary(cell => cell.CellReference!.Value!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
            Assert.That(cells["B3"].CellFormula?.Text, Is.EqualTo("ROUND(B2*(1+Zinssatz),2)"));
            Assert.That(cells["B3"].CellValue?.Text, Is.EqualTo("102.5"));
            Assert.That(cells["C3"].CellValue?.Text, Is.EqualTo("höher"));
            Assert.That(cells["A3"].InnerText, Is.EqualTo("=B2"), "A formula in a column of texts stays a text.");
            Assert.That(workbook.Descendants<Sheet>().Select(sheet => sheet.Name?.Value), Is.EqualTo(new[] { "Umsatz", "Inputs" }));
            Assert.That(workbook.Descendants<DefinedName>().Select(name => name.Name?.Value), Is.EqualTo(new[] { "Zinssatz", "Alt" }));
            Assert.That((int?)result["formulas"], Is.EqualTo(2));
            Assert.That(outcome.Trace.ComputedFormulas, Is.EqualTo(2), "The user sees who computed the numbers.");
            Assert.That(result["formula_results"]!.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS), Is.EqualTo("""{"B3":102.5,"C3":"höher"}"""));
            Assert.That(result["formula_results_left_out"], Is.Null);
            Assert.That((int?)result["text_cells_beginning_with_equals_sign"], Is.EqualTo(1));
            Assert.That(result["inputs_no_formula_uses"]!.ToJsonString(), Is.EqualTo("""["Alt"]"""));
            Assert.That((string?)result["inputs_sheet"], Is.EqualTo("Inputs"), "The model tells the user where to find the values.");
            Assert.That(result["inputs_not_in_file"], Is.Null);
            Assert.That(outcome.Trace.ArgumentsJson, Does.Not.Contain("Zinssatz"), "The trace repeats no content.");
            Assert.That((string?)JsonNode.Parse(this.runtime.ComputedTables.Single())!["rows"]![2]![1]!["text"], Is.EqualTo("=ROUND(B2*(1+zinssatz),2)"));
        }
    }

    [Test]
    public async Task TheModelLearnsTheSheetOfTheInputValuesAlsoWhenTheTableTookItsName()
    {
        this.runtime.ComputedFormulas = COMPUTED_SALES;

        var outcome = await this.CallAsync("Umsatz.xlsx", SALES_ROWS, columns: SALES_COLUMNS, sheet: "inputs", inputs: SALES_INPUTS);

        using var document = SpreadsheetDocument.Open(this.PathOf("Umsatz.xlsx"), isEditable: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)JsonNode.Parse(outcome.Content)!["inputs_sheet"], Is.EqualTo("Inputs 2"));
            Assert.That(document.WorkbookPart!.Workbook!.Descendants<Sheet>().Last().Name?.Value, Is.EqualTo("Inputs 2"));
        }
    }

    [Test]
    public async Task ATextFileHoldsTheResultsOfItsFormulas()
    {
        this.runtime.ComputedFormulas = COMPUTED_SALES_WITHOUT_INPUTS;

        var outcome = await this.CallAsync("Umsatz.csv", SALES_ROWS, columns: SALES_COLUMNS);
        var description = await this.DescribeAsync("Neu.csv", SALES_ROWS, columns: SALES_COLUMNS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.PathOf("Umsatz.csv")), Is.EqualTo("Jahr,Wert,Urteil\r\n2026,100,\r\n'=B2,102.5,höher\r\n"), outcome.Content);
            Assert.That((int?)JsonNode.Parse(outcome.Content)!["formulas"], Is.EqualTo(2));
            Assert.That(JsonNode.Parse(outcome.Content)!["inputs_not_in_file"], Is.Null);
            Assert.That(description, Does.EndWith("The number of formulas, which AI Studio computed itself, is [2], and the file will hold only their results."));
            Assert.That(outcome.Trace.ComputedFormulas, Is.EqualTo(2));
        }
    }

    /// <summary>
    /// A user who has an Excel file often wants the same table as a CSV file as well, and the model passes the same call.
    /// </summary>
    [TestCase("Umsatz.csv", ',')]
    [TestCase("Umsatz.tsv", '\t')]
    public async Task TheSameCallWorksForATextFileWhichLeavesOutTheInputValues(string name, char separator)
    {
        this.runtime.ComputedFormulas = COMPUTED_SALES;

        var outcome = await this.CallAsync(name, SALES_ROWS, columns: SALES_COLUMNS, inputs: SALES_INPUTS);
        var description = await this.DescribeAsync($"Neu {name}", SALES_ROWS, columns: SALES_COLUMNS, inputs: SALES_INPUTS);

        var result = JsonNode.Parse(outcome.Content)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.PathOf(name)), Is.EqualTo("Jahr,Wert,Urteil\r\n2026,100,\r\n'=B2,102.5,höher\r\n".Replace(',', separator)), outcome.Content);
            Assert.That(result["inputs_not_in_file"]!.ToJsonString(), Is.EqualTo("""["Zinssatz","Alt"]"""));
            Assert.That(result["inputs_sheet"], Is.Null);
            Assert.That(description, Does.EndWith("The number of formulas, which AI Studio computed itself, is [2], and the file will hold only their results. The number of input values is [2], and the file will not hold them."));
        }
    }

    [TestCase("Umsatz.xlsx")]
    [TestCase("Umsatz.csv")]
    public async Task TheModelLearnsTheResultsWithTheDecimalsTheUserSees(string name)
    {
        this.runtime.ComputedFormulas = Computed("""{"cell":{"row":2,"column":2},"formula":"1/3","value":{"kind":"Number","number":0.3333333333333333}},{"cell":{"row":2,"column":3},"formula":"1/3","value":{"kind":"Number","number":0.3333333333333333}}""");

        var outcome = await this.CallAsync(name, """[["a","=1/3","=1/3"]]""", columns: """[{"name":"Posten","type":"text","format":""},{"name":"Anteil","type":"number","format":"0.0%"},{"name":"Wert","type":"number","format":""}]""");

        Assert.That(JsonNode.Parse(outcome.Content)!["formula_results"]!.ToJsonString(), Is.EqualTo("""{"B2":0.333,"C2":0.333333333333333}"""), outcome.Content);
    }

    [Test]
    public async Task TheConfirmationNamesTheFormulasAndTheInputValues()
    {
        this.runtime.ComputedFormulas = COMPUTED_SALES;

        var description = await this.DescribeAsync("Umsatz.xlsx", SALES_ROWS, columns: SALES_COLUMNS, inputs: SALES_INPUTS);

        Assert.That(description, Does.EndWith("The number of formulas, which AI Studio computed itself, is [2]. The number of input values, which stand on a sheet of their own, is [2]."));
    }

    [TestCase("de-DE", true)]
    [TestCase("en-US", false)]
    public async Task ANumberWithinATextLooksLikeInTheLanguageOfTheUser(string ietfTag, bool usesDecimalComma)
    {
        this.runtime.ComputedFormulas = COMPUTED_SALES_WITHOUT_INPUTS;
        var access = new FileWritingAccess(FileWritingSettings.Read(new Dictionary<string, string>()), this.chat, Path.Combine(this.testRoot, "home"), this.writeFolder, LinuxPackageType.NOT_APPLICABLE);
        var request = CreateTableTool.ReadRequest(DescribedToolCall.Arguments(Arguments("Umsatz.tsv", SALES_ROWS, columns: SALES_COLUMNS).ToJsonString()));

        await this.CreateTool().DescribeRequestAsync(request, access, ietfTag, reportingScope: null, CancellationToken.None);

        Assert.That((bool?)JsonNode.Parse(this.runtime.ComputedTables.Single())!["uses_decimal_comma"], Is.EqualTo(usesDecimalComma));
    }

    [Test]
    public async Task ALongTableNamesItsFirstAndLastResults()
    {
        var cells = Enumerable.Range(2, 50).ToList();
        this.runtime.ComputedFormulas = Computed(string.Join(',', cells.Select(row => $$$"""{"cell":{"row":{{{row}}},"column":2},"formula":"A{{{row}}}*2","value":{"kind":"Number","number":{{{row}}}}}""")));

        var outcome = await this.CallAsync("Lang.xlsx", $"[{string.Join(',', cells.Select(row => $"[\"\",\"=A{row}*2\"]"))}]");

        var result = JsonNode.Parse(outcome.Content)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(((JsonObject)result["formula_results"]!).Select(entry => entry.Key), Is.EqualTo((string[])[..Enumerable.Range(2, 20).Select(row => $"B{row}"), ..Enumerable.Range(32, 20).Select(row => $"B{row}")]));
            Assert.That((int?)result["formula_results_left_out"], Is.EqualTo(10));
        }
    }

    [TestCase("""{"code":"CIRCULAR_REFERENCE","cell":{"row":3,"column":2},"subject":"","character":null,"related_cells":[]}""", "B3 ('=ROUND(B2*(1+zinssatz),2)'): The formula depends on its own result.")]
    [TestCase("""{"code":"INVALID_INPUT_NAME","cell":null,"subject":"Zins 1","character":null,"related_cells":[]}""", "The name of the input value 'Zins 1' cannot stand in a formula")]
    public async Task AFormulaWhichDoesNotWorkGoesBackToTheModelWithoutAnyQuestion(string issue, string expectedText)
    {
        this.runtime.ComputedFormulas = $$"""{"success":true,"message":"","issues":[{{issue}}],"results":[],"input_names":[]}""";

        var refusal = await this.RefusalInBothAsync<ArgumentException>(Arguments("Umsatz.xlsx", SALES_ROWS, columns: SALES_COLUMNS, inputs: SALES_INPUTS));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain(expectedText));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [TestCase("""{"kind":"Number","number":46381.5}""", "The result is 46381.5, but the column is of the type date")]
    [TestCase("""{"kind":"Number","number":59}""", "from 61, which is 1900-03-01, to 2958465, which is 9999-12-31")]
    [TestCase("""{"kind":"Text","text":"\u0007"}""", "The result holds a control character")]
    public async Task AResultWhichFitsNoCellIsRefused(string value, string expectedText)
    {
        this.runtime.ComputedFormulas = Computed($$"""{"cell":{"row":2,"column":1},"formula":"A1","value":{{value}}}""");

        var refusal = await this.RefusalInBothAsync<ArgumentException>(Arguments("Tage.xlsx", """[["=A1"]]""", columns: """[{"name":"Tag","type":"date"}]"""));

        Assert.That(refusal, Does.Contain("A2 ('=A1'): The result ").And.Contain(expectedText));
    }

    [TestCase(null)]
    [TestCase("""{"success":true,"message":"","issues":[],"results":[],"input_names":[]}""", Description = "The runtime left out a result.")]
    public async Task AFailureOfTheRuntimeNeverLeavesATableWithoutItsResults(string? answer)
    {
        this.runtime.ComputedFormulas = answer;

        var outcome = await this.CallAsync("Umsatz.xlsx", SALES_ROWS, columns: SALES_COLUMNS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)JsonNode.Parse(outcome.Content)!["error"]!["code"], Is.EqualTo(FileWritingErrorCodes.NOT_CREATED));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [Test]
    public async Task NothingIsComputedWithoutNeed()
    {
        this.CreateFile("Alt.xlsx", "alt");

        await this.CallAsync("Neu.xlsx", """[["=1+1","1"]]""");
        var existing = await this.CallAsync("Alt.xlsx", """[["a","=1+1"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(existing.Content, Does.Contain(FileWritingErrorCodes.EXISTS));
            Assert.That(this.runtime.ComputedTables, Is.Empty);
        }
    }

    [TestCase("Neu.csv", """[["a","=1+1"]]""", "append", null, "'append', and 1 of the cells hold a formula")]
    [TestCase("Neu.csv", """[["a","=1+1"],["b","1234567890123456"]]""", null, null, "In an Excel file and in a table with formulas, a number keeps at most 15 digits")]
    [TestCase("Neu.tsv", """[["a","1"]]""", "append", """[{"name":"Zins","type":"number","value":"1"}]""", "rows which are added to a file hold none, but argument 'if_exists' was 'append', and argument 'inputs' had 1 values.")]
    [TestCase("Neu.csv", """[["a","1"]]""", null, """[{"name":"Beginn","type":"date","value":"1899-12-31"}]""", "The input value 'Beginn' cannot be '1899-12-31'.")]
    [TestCase("Neu.xlsx", """[["a","1"]]""", null, """[{"name":"Beginn","type":"date","value":"1899-12-31"}]""", "The input value 'Beginn' cannot be '1899-12-31'.")]
    public async Task WhatFormulasCannotDoIsRefused(string name, string rows, string? ifExists, string? inputs, string expectedText)
    {
        var refusal = await this.RefusalInBothAsync<ArgumentException>(Arguments(name, rows, ifExists, inputs: inputs));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain(expectedText));
            Assert.That(this.runtime.ComputedTables, Is.Empty);
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Is.Empty);
        }
    }

    [TestCase("Tabelle.ods")]
    [TestCase("Tabelle.xls")]
    [TestCase("Tabelle.xlsm")]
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
        this.known.AddReadFile(this.PathOf("Alt.csv"));

        var created = await this.DescribeAsync("Neu.csv", """[["a","1"],["b","2"]]""", "append");
        var appended = await this.DescribeAsync("Alt.csv", """[["a","1"],["b","2"]]""", "append");
        var overwritten = await this.DescribeAsync("Alt.csv", """[["a","1"]]""", "overwrite");
        var existing = await this.RefusalOfAsync("Alt.csv", """[["a","1"]]""");
        var mismatch = await this.DescribeAsync("Anders.csv", """[["a","1"]]""", "append");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Does.Contain($"[{this.PathOf("Neu.csv")}]").And.Contain("The number of rows below the header is [2], and the number of columns is [2]."));
            Assert.That(appended, Does.Contain($"[{this.PathOf("Alt.csv")}]").And.Contain("The number of new rows is [2]."));
            Assert.That(overwritten, Does.Contain("The number of rows below the header is [1]"));
            Assert.That(existing, Does.Contain("Alt (2).csv"));
            Assert.That(mismatch, Is.EqualTo($"The AI wants to add rows to the table '[{this.PathOf("Anders.csv")}]', but that table has other columns, so nothing will be added. The AI wants to learn the names of these columns to adapt its rows."), "The user decides on what the AI learns about their file.");
        }
    }

    [Test]
    public async Task TheConfirmationAsksAsFirmlyAsTheCallDemands()
    {
        this.CreateFile("Alt.csv", "Artikel;Preis €\n");
        this.known.AddReadFile(this.PathOf("Alt.csv"));
        var tool = this.CreateTool();
        var executor = this.CreateToolExecutor(this.filteringService);

        var requirements = new List<ToolApprovalRequirement>();
        foreach (var arguments in new[] { Arguments("Neu.csv", "[]"), Arguments("Alt.csv", """[["a","1"]]""", "append"), Arguments("Alt.csv", "[]", "overwrite") })
            requirements.Add(await executor.GetCallApprovalRequirementAsync(tool.GetDefinition(), tool, arguments.ToJsonString(), this.chat, new NoProvider(), this.known, CancellationToken.None));

        Assert.That(requirements, Is.EqualTo(new[] { ToolApprovalRequirement.ALWAYS, ToolApprovalRequirement.EVERY_CALL, ToolApprovalRequirement.EVERY_CALL }));
    }

    private static JsonObject Arguments(string name, string rows, string? ifExists = null, string columns = """[{"name":"Artikel","type":"text"},{"name":"Preis €","type":"number"}]""", string? sheet = null, string? inputs = null)
    {
        var arguments = new JsonObject
        {
            ["path"] = $"Ablage/{name}",
            ["columns"] = JsonNode.Parse(columns),
            ["rows"] = JsonNode.Parse(rows),
        };

        if (ifExists is not null)
            arguments["if_exists"] = ifExists;

        if (sheet is not null)
            arguments["sheet"] = sheet;

        if (inputs is not null)
            arguments["inputs"] = JsonNode.Parse(inputs);

        return arguments;
    }

    private CreateTableTool CreateTool() => new(this.SettingsManager, this.CreateToolSettingsService(), new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), this.filteringService, new AIGeneratedContentDisclosureService(this.SettingsManager), new PromptInjectionGuardService(this.filteringService, this.SettingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance), NullLogger<CreateTableTool>.Instance);

    private async Task<ToolCallOutcome> CallAsync(string name, string rows, string? ifExists = null, string columns = """[{"name":"Artikel","type":"text"},{"name":"Preis €","type":"number"}]""", ToolApprovalRequirement confirmed = ToolApprovalRequirement.EVERY_CALL, string? sheet = null, string? inputs = null)
    {
        var tool = this.CreateTool();
        var outcome = await this.CreateToolExecutor(this.filteringService).ExecuteAsync("call-1", ToolSelectionRules.CREATE_TABLE_TOOL_ID, Arguments(name, rows, ifExists, columns, sheet, inputs).ToJsonString(), [(tool.GetDefinition(), tool)], new NoProvider(), this.chat, order: 1, confirmedRequirement: confirmed, knownFileContents: this.known);
        this.known.AddFinishedCall(outcome.KnownFileContents);
        return outcome;
    }

    private async Task<string> DescribeAsync(string name, string rows, string? ifExists = null, string columns = """[{"name":"Artikel","type":"text"},{"name":"Preis €","type":"number"}]""", string? inputs = null) => DescribedToolCall.Show(await this.CreateTool().DescribeCallAsync(DescribedToolCall.Arguments(Arguments(name, rows, ifExists, columns, inputs: inputs).ToJsonString()), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known)));

    /// <summary>
    /// Why the tool refuses a call before anybody is asked to confirm it.
    /// </summary>
    private Task<string> RefusalOfAsync(string name, string rows, string? ifExists = null) => DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.CreateTool(), Arguments(name, rows, ifExists).ToJsonString(), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known));

    /// <summary>
    /// Why the tool refuses a call, in the same words before anybody is asked and in its run.
    /// </summary>
    private Task<string> RefusalInBothAsync<TException>(JsonObject arguments) where TException : Exception => DescribedToolCall.RefusalBeforehandAndInTheRun<TException>(this.CreateTool(), arguments.ToJsonString(), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known));

    /// <summary>
    /// What the runtime answers for a table whose formulas it computed.
    /// </summary>
    private static string Computed(string results, string inputNames = "") => $$"""{"success":true,"message":"","issues":[],"results":[{{results}}],"input_names":[{{inputNames}}]}""";

    private void CreateFile(string name, string content) => File.WriteAllBytes(this.PathOf(name), Encoding.UTF8.GetBytes(content));

    private string PathOf(string name) => Path.Combine(this.writeFolder, name);
}