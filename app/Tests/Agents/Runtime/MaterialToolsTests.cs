using System.Text.Json.Nodes;

using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

using ComponentKind = AIStudio.Tools.Components;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// Checks how the runs of an agent team find and read the materials of their session, and what comes along with them.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class MaterialToolsTests : ControlToolTestBase
{
    private static readonly OutboundDataRequirement MAILBOX = new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c");

    private TestAgentRun run = null!;
    private ChatThread thread = null!;
    private ReadMaterialTool readMaterial = null!;
    private ListMaterialsTool listMaterials = null!;

    [SetUp]
    public void CreateTools()
    {
        this.readMaterial = new(this.SettingsManager, this.Store, this.GuardService);
        this.listMaterials = new(this.SettingsManager, this.Store, this.GuardService);
        this.run = new(ToolSelectionRules.READ_MATERIAL_TOOL_ID, ToolSelectionRules.LIST_MATERIALS_TOOL_ID) { SessionKey = this.Session.Key };
        this.thread = new() { RuntimeToolHarness = this.run };
    }

    [Test]
    public async Task APageBringsAlongWhatTheToolBehindItBroughtAlong()
    {
        var text = $"{new string('a', AgentMaterialStore.PAGE_SIZE)}The second page. See https://example.org/found and https://example.com/made-up.";
        await this.Store.AddAsync(this.Session, new(AgentMaterialKind.REPORT, "A report", text, ChatRestrictions.NONE with { OutboundData = MAILBOX })
        {
            Sources = [new("Library", "https://example.org/", SourceOrigin.TOOL)],
            Passages = [new() { SourceUrl = "https://example.org/", Text = "aaa" }, new() { SourceUrl = "https://example.org/", Text = "The second page." }],
            WebAddressesFromTools = ["https://example.org:443/found"],
        });

        var outcome = await this.CallAsync(this.readMaterial, """{"material_id":"m1","page":2}""");
        var json = JsonNode.Parse(outcome.Content)!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["material_id"]!.GetValue<string>(), Is.EqualTo("m1"));
            Assert.That(json["kind"]!.GetValue<string>(), Is.EqualTo("report"));
            Assert.That(json["title"]!.GetValue<string>(), Is.EqualTo("A report"));
            Assert.That(json["page"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(json["page_count"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(json["text"]!.GetValue<string>(), Does.StartWith("The second page."));
            Assert.That(outcome.RequiredOutboundDataRestriction, Is.EqualTo(MAILBOX));
            Assert.That(outcome.Sources.Single().Title, Is.EqualTo("Library"));
            Assert.That(outcome.Passages.Select(passage => passage.Text), Is.EqualTo(new[] { "The second page." }), "The passage on the first page was not read.");
            Assert.That(outcome.ReturnedWebAddresses, Is.EqualTo(new[] { "https://example.org:443/found" }), "A model wrote the other address, and may have put anything into it.");
        }
    }

    [Test]
    public async Task ATextPassesTheFilterOnceMore()
    {
        await this.AddAsync("A title", $"A note. {SUSPICIOUS_PASSAGE}");

        var outcome = await this.CallAsync(this.readMaterial, """{"material_id":"m1","page":1}""");

        Assert.That(JsonNode.Parse(outcome.Content)!["text"]!.GetValue<string>(), Is.EqualTo($"A note. {FakeRuntime.REDACTION_MARKER}"));
    }

    [Test]
    public async Task AProviderGetsNoMaterialItMayNotSee()
    {
        await this.Store.AddAsync(this.Session, new(AgentMaterialKind.TOOL_RESULT, "A search", "Something internal", ChatRestrictions.NONE with { DataSecurity = DataSourceSecurity.SELF_HOSTED }));

        var outcome = await this.CallAsync(this.readMaterial, """{"material_id":"m1","page":1}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
            Assert.That(outcome.Content, Does.Contain("may not see").And.Not.Contain("internal"));
        }
    }

    [TestCase("""{"material_id":"m2","page":1}""", "there is none with the ID 'm2'")]
    [TestCase("""{"material_id":"../session","page":1}""", "there is none with the ID '../session'")]
    [TestCase("""{"material_id":"m1","page":2}""", "the material 'm1' has 1 page only")]
    [TestCase("""{"material_id":"m1","page":0}""", "'page' must be a positive integer")]
    [TestCase("""{"page":1}""", "Missing required argument 'material_id'")]
    public async Task AWrongArgumentIsRefused(string argumentsJson, string refusal)
    {
        await this.AddAsync("A title", "A text");

        var outcome = await this.CallAsync(this.readMaterial, argumentsJson);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.ERROR));
            Assert.That(outcome.Content, Does.Contain(refusal));
        }
    }

    /// <summary>
    /// A title alone may tell what a mail is about, so a run hears only that there is more.
    /// </summary>
    [Test]
    public async Task AListNamesOnlyWhatTheRunMayKnow()
    {
        await this.Store.AddAsync(this.Session, new(AgentMaterialKind.TOOL_RESULT, "Result of web_search", "Public", ChatRestrictions.NONE) { Summary = $"Three pages. {SUSPICIOUS_PASSAGE}", StepId = 2 });
        await this.Store.AddAsync(this.Session, new(AgentMaterialKind.REPORT, "The mail about the merger", "Internal", ChatRestrictions.NONE with { OutboundData = MAILBOX }));

        var beforehand = JsonNode.Parse((await this.CallAsync(this.listMaterials, """{"page":1}""")).Content)!.AsObject();
        this.thread.RequireOutboundDataRestriction(MAILBOX);
        var afterward = JsonNode.Parse((await this.CallAsync(this.listMaterials, """{"page":1}""")).Content)!.AsObject();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforehand["materials"]!.ToJsonString(), Is.EqualTo($$"""[{"material_id":"m1","kind":"tool_result","title":"Result of web_search","summary":"Three pages. {{FakeRuntime.REDACTION_MARKER}}","page_count":1,"step_id":2}]"""));
            Assert.That(beforehand["material_count"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(beforehand["withheld_count"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(beforehand.ToJsonString(), Does.Not.Contain("merger").And.Not.Contain("m2"));
            Assert.That(afterward["materials"]!.AsArray().Select(material => material!["material_id"]!.GetValue<string>()), Is.EqualTo(new[] { "m2", "m1" }), "The latest one comes first.");
            Assert.That(afterward["withheld_count"]!.GetValue<int>(), Is.Zero);
        }
    }

    [Test]
    public async Task ALongListComesInPages()
    {
        for (var number = 1; number <= ListMaterialsTool.PAGE_SIZE + 1; number++)
            await this.AddAsync($"Number {number}", "A text");

        var first = JsonNode.Parse((await this.CallAsync(this.listMaterials, """{"page":1}""")).Content)!;
        var second = JsonNode.Parse((await this.CallAsync(this.listMaterials, """{"page":2}""")).Content)!;
        var third = await this.CallAsync(this.listMaterials, """{"page":3}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first["materials"]!.AsArray(), Has.Count.EqualTo(ListMaterialsTool.PAGE_SIZE));
            Assert.That(first["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(second["materials"]!.AsArray().Single()!["title"]!.GetValue<string>(), Is.EqualTo("Number 1"));
            Assert.That(second["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(third.Content, Does.Contain("the list has 2 pages only"));
        }
    }

    [Test]
    public async Task ASessionWithoutMaterialsHasAnEmptyList()
    {
        var outcome = await this.CallAsync(this.listMaterials, """{"page":1}""");

        Assert.That(outcome.Content, Is.EqualTo("""{"materials":[],"page":1,"has_more":false,"material_count":0,"withheld_count":0}"""));
    }

    /// <summary>
    /// A chat never gets a control tool, and neither does anybody while the preview is switched off.
    /// </summary>
    [Test]
    public async Task OnlyARunGetsTheTools()
    {
        var registry = this.CreateRegistry([new CodeToolSource([this.readMaterial, this.listMaterials], [])]);
        var ofTheRun = await OfferedToolsAsync(this.thread);
        var withoutARun = await OfferedToolsAsync(new());
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Clear();
        var withoutThePreview = await OfferedToolsAsync(this.thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ofTheRun, Is.EqualTo(new[] { "read_material", "list_materials" }));
            Assert.That(withoutARun, Is.Empty);
            Assert.That(withoutThePreview, Is.Empty);
        }

        return;

        async Task<IEnumerable<string>> OfferedToolsAsync(ChatThread chatThread)
        {
            var context = this.ContextFor(ToolCapableProvider()) with { Component = ComponentKind.AGENT_MODE, ChatThread = chatThread };
            var offer = await registry.GetOfferAsync(context, [], mayRunTools: true);
            return offer.ToolsInContext.Select(tool => tool.Definition.Id);
        }
    }

    [Test]
    public async Task ACallSaysWhatItReads()
    {
        await this.AddAsync("A title", "A text");
        var sentence = await this.DescribeAsync(this.readMaterial, this.run, """{"material_id":"m1","page":1}""");

        Assert.That(sentence.Values.Select(value => value.Items.Single()), Is.EqualTo(new[] { "1", "m1" }));
    }

    private Task AddAsync(string title, string text) => this.Store.AddAsync(this.Session, new(AgentMaterialKind.NOTE, title, text, ChatRestrictions.NONE));

    private Task<ToolCallOutcome> CallAsync(IToolImplementation tool, string argumentsJson) => this.CallAsync(tool, this.thread, argumentsJson);
}