using System.Text.Json.Nodes;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.DocumentTemplateFilling;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks what Describe Document Template tells the model about a template, and when it offers itself.
/// </summary>
/// <remarks>
/// FakeRuntime plays the runtime, whose filter reads the names which come from the file.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class DescribeDocumentTemplateToolTests : ToolRegistryTestBase
{
    private const string MINUTES = "Protokoll ä ß € é ø ş ł ж 日本 한";
    private const string UNKNOWN_PLACEHOLDER = "meeting.dat";

    private string testFolder = string.Empty;
    private FakeRuntime runtime = null!;
    private RustService filteringService = null!;

    [SetUp]
    public void CreateFolder()
    {
        this.testFolder = Directory.CreateDirectory(Path.Join(TestHost.DATA_DIRECTORY, $"describe templates größe 日本 {Guid.NewGuid():N}")).FullName;
        this.runtime = new FakeRuntime(UNKNOWN_PLACEHOLDER);
        this.filteringService = new RustService(this.runtime);
    }

    [TearDown]
    public void RemoveFolder()
    {
        this.filteringService.Dispose();
        this.runtime.Dispose();
        Directory.Delete(this.testFolder, true);
    }

    [Test]
    public async Task APreparedTemplateTellsWhatItsPlaceholdersTakeAndWhichOnesCannotBeFilled()
    {
        await this.AddTemplateAsync(MINUTES, "Minutes.docx", TestWordFormTemplate.Create(new TestWordFormTemplateOptions(Placeholders: true)));

        var result = JsonNode.Parse((await this.CallAsync(MINUTES)).Content)!;

        var placeholders = result["placeholders"]!.AsArray();
        var date = placeholders.Single(placeholder => (string?)placeholder!["name"] == "meeting.date")!;
        var row = result["rows"]!.AsArray().Single()!;
        var unusable = result["unusable_placeholders"]!.AsArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)result["template"], Is.EqualTo(MINUTES));
            Assert.That((string?)result["format"], Is.EqualTo("docx"));
            Assert.That((bool?)result["is_prepared"], Is.True);
            Assert.That(NamesOf(placeholders), Is.EqualTo(new[] { "meeting.date", "meeting.start", "meeting.end", "meeting.participants", "toc", "content", "meeting.nextDate", "minutes.number" }));
            Assert.That(placeholders.Select(placeholder => (string?)placeholder!["type"]), Is.EqualTo(new[] { "date", "time", "time", "list", "generated", "content", "date", "text" }));
            Assert.That((string?)date["description"], Is.Not.Empty, "The catalog tells what the placeholder means.");
            Assert.That((string?)row["entry"], Is.EqualTo("agendaItem"));
            Assert.That(NamesOf(row["placeholders"]!.AsArray()), Is.EqualTo(new[] { "agendaItem.title", "agendaItem.content", "agendaItem.actions" }));
            Assert.That(NamesOf(unusable), Is.EqualTo(new[] { FakeRuntime.REDACTION_MARKER, "title" }), "The names come from the file, so they pass the filter.");
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "names" }));
            Assert.That(unusable.Select(placeholder => (string?)placeholder!["reason"]), Has.All.Not.Empty);
            Assert.That(result.ToJsonString(), Does.Not.Contain(this.testFolder), "The model never learns where the template lies.");
        }
    }

    [Test]
    public async Task ATemplateWhichLeavesOpenWhereTheTextGoesIsNotPrepared()
    {
        await this.AddTemplateAsync("Brief", "Letter.docx", TestPartlyPreparedTemplate.Create());
        await this.AddTemplateAsync("Bericht", "Report.docx", TestWordFormTemplate.Create(new TestWordFormTemplateOptions()));

        var letter = JsonNode.Parse((await this.CallAsync("Brief")).Content)!;
        var report = JsonNode.Parse((await this.CallAsync("Bericht")).Content)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((bool?)letter["is_prepared"], Is.False);
            Assert.That(NamesOf(letter["placeholders"]!.AsArray()), Is.EqualTo(new[] { "date" }));
            Assert.That((bool?)report["is_prepared"], Is.False);
            Assert.That(report["placeholders"]!.AsArray(), Is.Empty);
            Assert.That(report["rows"], Is.Null);
            Assert.That(report["unusable_placeholders"], Is.Null);
        }
    }

    [Test]
    public async Task AProviderBelowTheMinimumOfTheAnalysisReadsNoTextOfTheTemplate()
    {
        this.SettingsManager.ConfigurationData.DocumentStructureAnalysis.MinimumProviderConfidence = ConfidenceLevel.HIGH;
        await this.AddTemplateAsync(MINUTES, "Minutes.docx", TestWordFormTemplate.Create(new TestWordFormTemplateOptions(Placeholders: true)));

        var content = (await this.CallAsync(MINUTES)).Content;

        var unusable = JsonNode.Parse(content)!["unusable_placeholders"]!.AsArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(unusable, Has.Count.EqualTo(2));
            Assert.That(unusable.Select(placeholder => placeholder!["name"]), Has.All.Null);
            Assert.That(content, Does.Not.Contain($"\"{UNKNOWN_PLACEHOLDER}\""));
        }
    }

    [Test]
    public async Task AnUnknownNameIsRefusedWithTheNamesThereAre()
    {
        this.AddTemplate("Brief", Path.Join(this.testFolder, "Letter.docx"));
        this.AddTemplate("Folien", Path.Join(this.testFolder, "Slides.potx"));

        var outcome = await this.CallAsync("Vertrag");

        var error = JsonNode.Parse(outcome.Content)!["error"]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
            Assert.That((string?)error["code"], Is.EqualTo(FileWritingErrorCodes.TEMPLATE_INVALID));
            Assert.That((string?)error["message"], Does.Contain("'Vertrag'").And.Contain("'Brief'").And.Not.Contain("Folien"), "No document can come about from a template for slides.");
        }
    }

    [Test]
    public async Task AMissingFileIsRefusedWithoutItsPath()
    {
        this.AddTemplate("Brief", Path.Join(this.testFolder, "Missing.docx"));

        var outcome = await this.CallAsync("Brief");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Does.Contain(FileWritingErrorCodes.TEMPLATE_INVALID).And.Contain("'Brief'"));
            Assert.That(outcome.Content, Does.Not.Contain("Missing.docx"));
        }
    }

    [Test]
    public void EveryTemplateHasANameOfItsOwn()
    {
        this.AddTemplate("Brief", "/1.docx");
        this.AddTemplate("  brief\n", "/2.docx");
        this.AddTemplate("Brief (2)", "/3.docx");
        this.AddTemplate("Verma\u0308chtnis", "/4.docx");

        var templates = FillableDocumentTemplates.Of(this.SettingsManager);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(templates.Select(template => template.Name), Is.EqualTo(new[] { "Brief", "brief (2)", "Brief (2) (2)", "Verma\u0308chtnis" }));
            Assert.That(FillableDocumentTemplates.Get(templates, "BRIEF (2)").Template.FilePath, Is.EqualTo("/2.docx"));
            Assert.That(FillableDocumentTemplates.Get(templates, "Verm\u00E4chtnis").Template.FilePath, Is.EqualTo("/4.docx"), "Models may write a composed letter where the name has a decomposed one.");
        }
    }

    [Test]
    public async Task TheToolOffersItselfOnlyNextToTheOneWhichFillsATemplate()
    {
        var tool = this.CreateTool();
        var context = this.ContextFor(ToolCapableProvider()) with { CandidateToolIds = new HashSet<string>(StringComparer.Ordinal) { ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID } };
        var withoutTemplate = await tool.ResolveFunctionAsync(tool.GetDefinition(), context);

        this.AddTemplate("Brief", "/1.docx");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutTemplate, Is.Null);
            Assert.That(await tool.ResolveFunctionAsync(tool.GetDefinition(), context), Is.Not.Null);
            Assert.That(await tool.ResolveFunctionAsync(tool.GetDefinition(), context with { CandidateToolIds = new HashSet<string>(StringComparer.Ordinal) { ToolSelectionRules.WRITE_FILE_TOOL_ID } }), Is.Null);
        }
    }

    [Test]
    public async Task TheConfirmationNamesTheTemplate()
    {
        this.AddTemplate(MINUTES, "/1.docx");

        var description = await this.CreateTool().DescribeCallAsync(DescribedToolCall.Arguments(new JsonObject { ["template"] = MINUTES }.ToJsonString()), DescribedToolCall.Context());

        Assert.That(DescribedToolCall.Show(description), Does.Contain($"[{MINUTES}]"));
    }

    private static IEnumerable<string?> NamesOf(JsonArray placeholders) => placeholders.Select(placeholder => (string?)placeholder!["name"]);

    private DescribeDocumentTemplateTool CreateTool() => new(this.SettingsManager, new PromptInjectionGuardService(this.filteringService, this.SettingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance), NullLogger<DescribeDocumentTemplateTool>.Instance);

    private Task<ToolCallOutcome> CallAsync(string template)
    {
        var tool = this.CreateTool();
        return this.CreateToolExecutor().ExecuteAsync("call-1", ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID, new JsonObject { ["template"] = template }.ToJsonString(), [(tool.GetDefinition(), tool)], new NoProvider(), new AIStudio.Chat.ChatThread(), order: 1);
    }

    private async Task AddTemplateAsync(string name, string fileName, Stream template)
    {
        var path = Path.Join(this.testFolder, fileName);
        await using (template)
        await using (var file = File.Create(path))
            await template.CopyToAsync(file);

        this.AddTemplate(name, path);
    }

    private void AddTemplate(string name, string filePath) => this.SettingsManager.ConfigurationData.DocumentTemplates.Add(new DocumentTemplate(1, Guid.NewGuid().ToString(), name, filePath));
}