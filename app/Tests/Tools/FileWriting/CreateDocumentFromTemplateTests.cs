using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.DocumentTemplateFilling;
using AIStudio.Tests.Tools.FileSearch;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using Microsoft.Extensions.Logging.Abstractions;

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks whole calls of Create Document with a document template whose placeholders the model fills itself.
/// </summary>
/// <remarks>
/// AI Studio writes such a document without Pandoc, so every test runs on every computer. The runtime of the tests has no
/// Pandoc, so that the formulas stay LaTeX everywhere.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class CreateDocumentFromTemplateTests : ToolRegistryTestBase
{
    private const string MINUTES = "Protokoll ä ß € é ø ş ł ж 日本 한";
    private const string LETTER = "Brief";
    private const string PATH = "Ablage/Protokoll.docx";
    private const string SENTENCE = "Größe: 5 €, ø ş ł ж 日本 한, a\u0308.";
    private const string NOTICE = "This content was generated using artificial intelligence (AI).";

    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");

    private string testFolder = string.Empty;
    private string writeFolder = string.Empty;
    private string minutesPath = string.Empty;
    private ChatThread chat = null!;
    private KnownFileContents known = null!;
    private RustService rustService = null!;

    [SetUp]
    public async Task CreateFolderAndTemplates()
    {
        this.testFolder = Directory.CreateDirectory(Path.Join(TestHost.DATA_DIRECTORY, $"create from template größe 日本 {Guid.NewGuid():N}")).FullName;
        this.writeFolder = Path.Join(this.testFolder, "Ablage");
        this.chat = new ChatThread();
        this.known = new KnownFileContents();
        this.rustService = new RustService(PandocTestRuntime.WithoutPandoc(this.testFolder));
        this.SettingsManager.ConfigurationData.App.AddAIGeneratedContentDisclosure = false;
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal)
        {
            ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY),
            [FileWritingSettings.WRITE_FOLDER_SETTING] = this.writeFolder,
        };

        this.minutesPath = await this.AddTemplateAsync(MINUTES, "Minutes.docx", TestWordFormTemplate.Create(new TestWordFormTemplateOptions(Placeholders: true)));
        await this.AddTemplateAsync(LETTER, "Letter.docx", TestPartlyPreparedTemplate.Create());
    }

    [TearDown]
    public void RemoveFolder()
    {
        this.rustService.Dispose();
        Directory.Delete(this.testFolder, true);
    }

    [Test]
    public async Task TheValuesTheTextAndTheRowsGoIntoTheirPlaceholders()
    {
        this.SettingsManager.ConfigurationData.App.AddAIGeneratedContentDisclosure = true;

        var outcome = await this.CallAsync(FullArguments());

        Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
        using var document = this.Open();
        var mainPart = document.MainDocumentPart!;
        var body = mainPart.Document!.Body!;
        var paragraphs = body.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText).ToList();
        var headers = mainPart.HeaderParts.SelectMany(part => part.Header!.Descendants<W.Paragraph>()).Select(paragraph => paragraph.InnerText).ToList();
        var date = WordDates.LongDateOf(new DateOnly(2026, 12, 3), US_ENGLISH);
        var nextDate = WordDates.LongDateOf(new DateOnly(2027, 1, 7), US_ENGLISH);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(paragraphs, Does.Contain($"{MEETING_TEXT}{date} from {new TimeOnly(14, 30).ToString("t", US_ENGLISH)} to {new TimeOnly(15, 0).ToString("t", US_ENGLISH)}"));
            Assert.That(paragraphs, Does.Contain("Participants: Ms. Example, Łukasz Sample"), "One entry per line becomes a list within the sentence.");
            Assert.That(paragraphs, Is.SupersetOf(new[] { "Überblick", SENTENCE, NOTICE }));
            Assert.That(headers, Does.Contain($"{MINUTES_HEADER_TEXT}12").And.Contain(date));
            Assert.That(RowsOf(body), Is.EqualTo(new[] { $"{AGENDA_TOPIC_LABEL}|{AGENDA_ACTIONS_LABEL}", $"Budget|Erster Punkt|Zweiter Punkt||{SENTENCE}|Ms. Example sends the plan", "Ausblick 日本||", $"{NEXT_MEETING_LABEL}|{nextDate}" }), "An empty paragraph separates the list from the text below it, since the style of the template leaves no space.");
            Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document).Select(error => error.Description), Is.Empty);
        }
    }

    [Test]
    public async Task TheModelLearnsWhatTheDocumentLacksButNothingOfWhatItHolds()
    {
        var arguments = FullArguments();
        arguments["placeholders"] = PairsOf(("Meeting.Date", "2026-12-03"), ("meeting.end", " "));
        arguments["rows"] = new JsonArray();

        var outcome = await this.CallAsync(arguments);

        var result = JsonNode.Parse(outcome.Content)!;
        var issues = result["issues"]!.AsArray().Select(issue => (string)issue!).ToList();
        using var document = this.Open();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)result["path"], Is.EqualTo(PATH));
            Assert.That((string?)result["template"], Is.EqualTo(MINUTES));
            Assert.That((string?)result["format"], Is.EqualTo("docx"));
            Assert.That(issues, Has.Count.EqualTo(3), outcome.Content);
            Assert.That(issues[0], Does.EndWith("'meeting.start', 'meeting.end', 'meeting.participants', 'meeting.nextDate', 'minutes.number'."), "An empty value is no value.");
            Assert.That(issues[1], Does.Contain("'agendaItem'"));
            Assert.That(issues[2], Does.Contain("(2)"), "The names of the unusable placeholders come from the file.");
            Assert.That(outcome.Content, Does.Not.Contain("Überblick").And.Not.Contain("2026").And.Not.Contain(this.testFolder));
            Assert.That(outcome.Trace.WrittenFiles, Has.Count.EqualTo(1));
            Assert.That(RowsOf(document.MainDocumentPart!.Document!.Body!), Has.Length.EqualTo(2), "The row which repeats goes without an entry.");
        }
    }

    [Test]
    public async Task TheTraceKeepsNoneOfTheValues()
    {
        var outcome = await this.CallAsync(FullArguments());

        var traced = JsonNode.Parse(outcome.Trace.ArgumentsJson)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)traced["template"], Is.EqualTo(MINUTES));
            Assert.That((string?)traced["placeholders"], Does.EndWith(ToolCallHistoryNote.LEFT_OUT_MARK), "The document holds them, and the chat would hold them twice.");
            Assert.That((string?)traced["rows"], Does.EndWith(ToolCallHistoryNote.LEFT_OUT_MARK));
        }
    }

    [Test]
    public async Task ATemplateWhichTakesEverythingInRowsNeedsNoText()
    {
        await this.AddTemplateAsync("Tabelle", "Table.docx", WithoutContentPlaceholder());
        var arguments = FullArguments("Tabelle");
        arguments["content"] = string.Empty;

        var outcome = await this.CallAsync(arguments);
        arguments["content"] = "Ein Text.";
        var refused = await this.CallAsync(arguments, FileWritingToolCalls.OVERWRITE);

        using var document = this.Open();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
            Assert.That(RowsOf(document.MainDocumentPart!.Document!.Body!), Has.Length.EqualTo(4));
            Assert.That(MessageOf(refused), Does.StartWith("The document template 'Tabelle' has no placeholder 'content', so the text in 'content' has no place in it.").And.Contain("The placeholders of its rows which repeat are: 'agendaItem.title', 'agendaItem.content', 'agendaItem.actions'."));
        }
    }

    [Test]
    public async Task TheDateOfTodayFillsThePlaceholderForItAndTheModelLearnsSo()
    {
        await this.AddTemplateAsync("Vermerk", "Note.docx", WithDate());
        var arguments = Arguments("Vermerk", "Ein Text.");

        var outcome = await this.CallAsync(arguments);
        arguments["placeholders"] = PairsOf(("date", "2026-02-01"));
        var dated = await this.CallAsync(arguments, FileWritingToolCalls.OVERWRITE);

        using var document = this.Open();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Does.Contain("The placeholder 'date' got the date of today, since the call gave it no value."));
            Assert.That(dated.Content, Does.Not.Contain("the date of today"));
            Assert.That(document.MainDocumentPart!.Document!.Body!.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText), Does.Contain($"Date: {WordDates.LongDateOf(new DateOnly(2026, 2, 1), US_ENGLISH)}"));
        }
    }

    [Test]
    public async Task WithoutTheAITaskATemplateWhichIsNotPreparedTakesTheTextInPlaceOfItsBodyAndNothingElse()
    {
        this.SettingsManager.ConfigurationData.DocumentTemplateFilling.IsEnabled = false;
        var arguments = Arguments(LETTER, $"# Einladung\n\n{SENTENCE}");

        var outcome = await this.CallAsync(arguments);
        arguments["placeholders"] = PairsOf(("date", "2026-02-01"));
        var refused = await this.CallAsync(arguments, FileWritingToolCalls.OVERWRITE);

        using var document = this.Open();
        var text = document.MainDocumentPart!.Document!.Body!.InnerText;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain(SENTENCE).And.Not.Contain("{{date}}"));
            Assert.That(outcome.Content, Does.Contain("The text took the place of the whole body"));
            Assert.That(MessageOf(refused), Does.Contain("do not say where the text of the document goes"));
        }
    }

    [Test]
    public async Task WithoutPandocTheFormulasStayLatexAndTheModelLearnsSo()
    {
        var outcome = await this.CallAsync(Arguments(MINUTES, "Mit $x^2$ dazu."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), "Only a document without a template needs Pandoc.");
            Assert.That(outcome.Content, Does.Contain("The formulas of the document are still LaTeX"));
        }
    }

    [TestCase("""{"placeholders":[{"name":"meeting.dat","value":"x"}]}""", "has no placeholder 'meeting.dat' which the AI can fill. The placeholders of the document template are: 'meeting.date', 'meeting.start', 'meeting.end', 'meeting.participants', 'content', 'meeting.nextDate', 'minutes.number'.")]
    [TestCase("""{"placeholders":[{"name":"toc","value":"x"}]}""", "AI Studio fills the placeholder 'toc' itself")]
    [TestCase("""{"placeholders":[{"name":"content","value":"x"}]}""", "takes the text of the argument 'content'")]
    [TestCase("""{"placeholders":[{"name":"agendaItem.title","value":"x"}]}""", "its values belong into 'rows'")]
    [TestCase("""{"placeholders":[{"name":"minutes.number","value":"1"},{"name":"Minutes.Number","value":"2"}]}""", "gives the placeholder 'minutes.number' two values")]
    [TestCase("""{"placeholders":[{"name":"meeting.date","value":"3. Dezember 2026"}]}""", $"The value for the placeholder 'meeting.date' of the document template '{MINUTES}' is no date of the form YYYY-MM-DD.")]
    [TestCase("""{"placeholders":[{"name":"meeting.start","value":"halb drei"}]}""", $"The value for the placeholder 'meeting.start' of the document template '{MINUTES}' is no time of the form HH:mm.")]
    [TestCase("""{"rows":[{"values":[{"name":"meeting.date","value":"2026-12-03"}]}]}""", "its value belongs into 'placeholders'")]
    [TestCase("""{"rows":[{"values":[{"name":"agendaItem.owner","value":"x"}]}]}""", "The placeholders of its rows which repeat are: 'agendaItem.title', 'agendaItem.content', 'agendaItem.actions'.")]
    [TestCase("""{"rows":[{"values":[{"name":"agendaItem.title","value":"x"}]},{"values":[{"name":"agendaItem.title","value":" "}]}]}""", "Row 2 of 'rows' contains no value at all")]
    [TestCase("""{"rows":[{"values":[{"name":"agendaItem.title","value":"x"},{"name":"agendaItem.title","value":"y"}]}]}""", "two values in row 1 of 'rows'")]
    [TestCase("""{"content":"```\nx","rows":[{"values":[{"name":"agendaItem.content","value":"x"}]}]}""", "The Markdown for the placeholder 'content' of the document template")]
    [TestCase("""{"content":" "}""", "The call contains nothing for the document template")]
    public async Task WhatTheTemplateDoesNotTakeIsRefusedWithWhatIsWrong(string changes, string expectedMessage)
    {
        var arguments = Arguments(MINUTES, "Ein Text.");
        foreach (var (name, value) in JsonNode.Parse(changes)!.AsObject())
            arguments[name] = value?.DeepClone();

        var outcome = await this.CallAsync(arguments);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.TEMPLATE_INVALID));
            Assert.That(MessageOf(outcome), Does.Contain(expectedMessage));
            Assert.That(File.Exists(Path.Join(this.writeFolder, "Protokoll.docx")), Is.False);
        }
    }

    [Test]
    public async Task ATextWhoseCodeBlockNeverClosesIsFineAtTheEnd()
    {
        var outcome = await this.CallAsync(Arguments(MINUTES, "Ein Text.\n\n```\nCode"));

        Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
    }

    [Test]
    public async Task ValuesWithoutATemplateAreRefused()
    {
        var arguments = Arguments(MINUTES, "Ein Text.");
        arguments.Remove("template");
        arguments["placeholders"] = PairsOf(("meeting.date", "2026-12-03"));

        Assert.That((await this.CallAsync(arguments)).Content, Does.Contain("names no document template"));
    }

    [Test]
    public async Task ATemplateGivesNoOpenDocumentText()
    {
        var arguments = Arguments(MINUTES, "Ein Text.");
        arguments["path"] = "Ablage/Protokoll.odt";

        var outcome = await this.CallAsync(arguments);
        var beforehand = await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.CreateTool(), arguments.ToJsonString(), DescribedToolCall.Context(chatThread: this.chat));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.UNSUPPORTED_FORMAT));
            Assert.That(MessageOf(outcome), Does.Contain($"'{MINUTES}'").And.Contain("'Ablage/Protokoll.odt' is none"));
            Assert.That(beforehand, Is.EqualTo(MessageOf(outcome)), "No other folder helps, so nobody is asked.");
        }
    }

    [Test]
    public async Task ATemplateNeverReplacesItself()
    {
        this.chat.Folders.Add(ChatFolders.ReadAndWrite(Path.GetDirectoryName(this.minutesPath)!));
        var before = await File.ReadAllBytesAsync(this.minutesPath);
        var arguments = Arguments(MINUTES, "Ein Text.");
        arguments["path"] = $"{Path.GetFileName(Path.GetDirectoryName(this.minutesPath))}/Minutes.docx";

        var outcome = await this.CallAsync(arguments, FileWritingToolCalls.OVERWRITE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MessageOf(outcome), Does.Contain($"is the document template '{MINUTES}' itself"));
            Assert.That(await File.ReadAllBytesAsync(this.minutesPath), Is.EqualTo(before));
        }
    }

    [Test]
    public async Task AnUnknownTemplateIsRefusedWithTheNamesThereAre()
    {
        var outcome = await this.CallAsync(Arguments("Vertrag", "Ein Text."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.TEMPLATE_INVALID));
            Assert.That(MessageOf(outcome), Does.Contain($"'{MINUTES}', '{LETTER}'"));
        }
    }

    [Test]
    public async Task TheConfirmationNamesTheTemplate()
    {
        var description = DescribedToolCall.Show(await this.CreateTool().DescribeCallAsync(DescribedToolCall.Arguments(FullArguments().ToJsonString()), DescribedToolCall.Context(chatThread: this.chat)));

        Assert.That(description, Does.EndWith($"The file gets its look from the document template '[{MINUTES}]'."));
    }

    [Test]
    public async Task OnlyWithATemplateDoesTheFunctionSpeakOfThem()
    {
        var tool = this.CreateTool();
        var context = new ToolResolutionContext { Provider = AIStudio.Settings.Provider.NONE, Component = AIStudio.Tools.Components.CHAT, ProviderConfidence = ConfidenceLevel.HIGH, ChatThread = this.chat };

        var withTemplates = await tool.ResolveFunctionAsync(tool.GetDefinition(), context);
        var instructionsWithTemplates = await tool.ResolveSystemPromptInstructionsAsync(tool.GetDefinition(), context);
        this.SettingsManager.ConfigurationData.DocumentTemplates.Clear();
        var without = await tool.ResolveFunctionAsync(tool.GetDefinition(), context);
        var instructionsWithout = await tool.ResolveSystemPromptInstructionsAsync(tool.GetDefinition(), context);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withTemplates!.DescriptionForLLM, Does.Contain($"\n- {MINUTES}\n- {LETTER}\n").And.Contain("\n- Ablage").And.Not.Contain(this.testFolder));
            Assert.That(NamesOf(withTemplates), Is.EqualTo(new[] { "path", "content", "template", "placeholders", "rows", "if_exists" }));
            Assert.That(instructionsWithTemplates, Does.Contain("`placeholders`"));
            Assert.That(without!.DescriptionForLLM, Does.Not.Contain("template"));
            Assert.That(NamesOf(without), Is.EqualTo(new[] { "path", "content", "if_exists" }));
            Assert.That(instructionsWithout, Does.Not.Contain("template"));
        }

        static IEnumerable<string> NamesOf(ToolFunctionDefinition function) => function.Parameters.GetProperty("properties").EnumerateObject().Select(property => property.Name);
    }

    private static JsonObject Arguments(string template, string content) => new() { ["path"] = PATH, ["content"] = content, ["template"] = template };

    private static JsonObject FullArguments(string template = MINUTES)
    {
        var arguments = Arguments(template, $"# Überblick\n\n{SENTENCE}");
        arguments["placeholders"] = PairsOf(("meeting.date", "2026-12-03"), ("meeting.start", "14:30"), ("meeting.end", "15:00"), ("meeting.participants", "Ms. Example\nŁukasz Sample"), ("meeting.nextDate", "2027-01-07"), ("minutes.number", "12"));
        arguments["rows"] = new JsonArray(
            new JsonObject { ["values"] = PairsOf(("agendaItem.title", "Budget"), ("agendaItem.content", $"- Erster Punkt\n- Zweiter Punkt\n\n{SENTENCE}"), ("agendaItem.actions", "Ms. Example sends the plan")) },
            new JsonObject { ["values"] = PairsOf(("agendaItem.title", "Ausblick 日本")) });

        return arguments;
    }

    private static JsonArray PairsOf(params (string Name, string Value)[] pairs) => new([..pairs.Select(pair => new JsonObject { ["name"] = pair.Name, ["value"] = pair.Value })]);

    /// <summary>
    /// The rows of the table of the agenda, each with the paragraphs of its cells.
    /// </summary>
    private static string[] RowsOf(W.Body body) => body.Elements<W.Table>()
        .Single(table => table.InnerText.StartsWith(AGENDA_TOPIC_LABEL, StringComparison.Ordinal))
        .Elements<W.TableRow>()
        .Select(row => string.Join('|', row.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText)))
        .ToArray();

    private static MemoryStream WithoutContentPlaceholder() => Change(body => body.Elements<W.Paragraph>().Single(paragraph => paragraph.InnerText.Contains("{{content}}")).Remove());

    private static MemoryStream WithDate() => Change(body => body.InsertAt(new W.Paragraph(new W.Run(new W.Text("Date: {{date}}") { Space = SpaceProcessingModeValues.Preserve })), 0));

    private static MemoryStream Change(Action<W.Body> change)
    {
        var stream = TestWordFormTemplate.Create(new TestWordFormTemplateOptions(Placeholders: true));
        using (var document = WordprocessingDocument.Open(stream, true))
            change(document.MainDocumentPart!.Document!.Body!);

        stream.Position = 0;
        return stream;
    }

    private static string? CodeOf(ToolCallOutcome outcome) => (string?)JsonNode.Parse(outcome.Content)?["error"]?["code"];

    private static string MessageOf(ToolCallOutcome outcome) => (string?)JsonNode.Parse(outcome.Content)?["error"]?["message"] ?? string.Empty;

    private async Task<string> AddTemplateAsync(string name, string fileName, MemoryStream content)
    {
        var filePath = Path.Join(this.testFolder, "Vorlagen", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        await using (content)
            await File.WriteAllBytesAsync(filePath, content.ToArray());

        this.SettingsManager.ConfigurationData.DocumentTemplates.Add(new DocumentTemplate(1, Guid.NewGuid().ToString(), name, filePath));
        return filePath;
    }

    private WordprocessingDocument Open() => WordprocessingDocument.Open(Path.Join(this.writeFolder, "Protokoll.docx"), false);

    private CreateDocumentTool CreateTool() => new(this.SettingsManager, this.CreateToolSettingsService(), new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), new AIGeneratedContentDisclosureService(this.SettingsManager), null!, null!, this.rustService, NullLogger<CreateDocumentTool>.Instance);

    private async Task<ToolCallOutcome> CallAsync(JsonObject arguments, string? ifExists = null)
    {
        if (ifExists is not null)
            arguments["if_exists"] = ifExists;

        var tool = this.CreateTool();
        var outcome = await this.CreateToolExecutor().ExecuteAsync("call-1", ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID, arguments.ToJsonString(), [(tool.GetDefinition(), tool)], new NoProvider(), this.chat, order: 1, confirmedRequirement: ToolApprovalRequirement.EVERY_CALL, knownFileContents: this.known);
        this.known.AddFinishedCall(outcome.KnownFileContents);
        return outcome;
    }
}