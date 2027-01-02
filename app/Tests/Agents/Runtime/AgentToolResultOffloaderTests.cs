using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.ToolCalling.Harness;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// Checks what becomes of the large tool results of a run of the agent team.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class AgentToolResultOffloaderTests : ToolCallingLoopTestBase
{
    private static readonly OutboundDataRequirement MAILBOX = new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c");

    private string dataDirectory = string.Empty;

    private AgentStorage storage = null!;

    private AgentMaterialStore store = null!;

    private AgentSession session = null!;

    private ChatThread thread = null!;

    [SetUp]
    public async Task CreateSessionAsync()
    {
        this.dataDirectory = Path.Join(Path.GetTempPath(), $"ai-studio-offloader-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.dataDirectory);
        this.storage = new(NullLogger<AgentStorage>.Instance, new() { DataDirectory = this.dataDirectory });
        this.store = new(this.storage, NullLogger<AgentMaterialStore>.Instance);
        this.session = new() { Name = "A task" };
        this.thread = new();
        await this.storage.CreateSessionAsync(this.session);
    }

    [TearDown]
    public void DeleteDataDirectory() => Directory.Delete(this.dataDirectory, recursive: true);

    private ToolCallingPolicy Policy() => new() { ResultOffloader = new AgentToolResultOffloader(this.store, this.session, this.thread, runId: 3, stepId: 2) };

    private Task<LoopRun> CallOnceAsync(ToolExecutionResult result, string toolId = TOOL_ID) => this.RunAsync(
        new([Completed(string.Empty, Call(toolName: toolId))], [Text(ANSWER), Completed(ANSWER)]),
        this.Policy(),
        OfferOf(new TestTool(Definition(toolId), execute: _ => result) { OutboundData = ToolOutboundData.NONE }),
        this.thread);

    private async Task<AgentMaterial> FindMaterialAsync() => (await this.store.TryFindAsync(this.session.Key, "m1"))!;

    private static string LongText() => $"The beginning.\n{new string('a', AgentToolResultOffloader.MINIMUM_CHARACTERS)} See https://example.org/the-end.";

    [Test]
    public async Task ALargeResultBecomesAMaterial()
    {
        var text = LongText();
        var source = new Source("Library", "https://example.org/", SourceOrigin.TOOL);
        var run = await this.CallOnceAsync(new() { TextContent = text, Sources = [source], Passages = [new() { SourceUrl = "https://example.org/", Text = "the-end" }] });

        var material = await this.FindMaterialAsync();
        var lastPage = (await this.store.TryReadPageAsync(this.session.Key, material, 2))!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results.Single().Content, Is.EqualTo($"The result has {text.Length} characters. It is stored under the ID `m1`, and only its first 4000 characters follow. Read it with `read_material`, as far as your task needs it. It has 2 pages, and what follows is the beginning of page 1.\n\n{text[..AgentToolResultOffloader.SHOWN_CHARACTERS]}"));
            Assert.That(material.Kind, Is.EqualTo(AgentMaterialKind.TOOL_RESULT));
            Assert.That(material.ToolId, Is.EqualTo(TOOL_ID));
            Assert.That(material.RunId, Is.EqualTo(3));
            Assert.That(material.StepId, Is.EqualTo(2));
            Assert.That(material.Summary, Does.StartWith("The beginning. aaa").And.Length.LessThan(400));
            Assert.That(material.Sources.Single().URL, Is.EqualTo(source.URL));
            Assert.That(material.WebAddressesFromTools, Is.EqualTo(new[] { "https://example.org:443/the-end" }));
            Assert.That(lastPage.Text, Does.EndWith("the-end."));
            Assert.That(lastPage.Passages.Single().Text, Is.EqualTo("the-end"));
        }
    }

    [Test]
    public async Task ASmallResultStaysWhole()
    {
        var text = new string('a', AgentToolResultOffloader.MINIMUM_CHARACTERS - 1);
        var run = await this.CallOnceAsync(new() { TextContent = text });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results.Single().Content, Is.EqualTo(text));
            Assert.That(await this.store.TryFindAsync(this.session.Key, "m1"), Is.Null);
        }
    }

    /// <summary>
    /// Otherwise, reading a material would never end.
    /// </summary>
    [TestCase(ToolSelectionRules.READ_MATERIAL_TOOL_ID)]
    [TestCase(ToolSelectionRules.DELEGATE_TASKS_TOOL_ID)]
    public async Task WhatComesFromAMaterialStaysWhole(string toolId)
    {
        var text = LongText();
        var run = await this.CallOnceAsync(new() { TextContent = text }, toolId);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results.Single().Content, Is.EqualTo(text));
            Assert.That(await this.store.TryFindAsync(this.session.Key, "m1"), Is.Null);
        }
    }

    /// <summary>
    /// The loop offers the result before the thread takes over what it demands. Taken from the thread alone, a mail would
    /// become a material which everybody may read.
    /// </summary>
    [Test]
    public async Task AMaterialDemandsWhatTheResultDemands()
    {
        await this.CallOnceAsync(new()
        {
            TextContent = LongText(),
            RequiredProviderConfidence = ConfidenceLevel.HIGH,
            RequiredDataSecurity = DataSourceSecurity.SELF_HOSTED,
            RequiredOutboundDataRestriction = MAILBOX,
        });

        var material = await this.FindMaterialAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(material.Restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(material.Restrictions.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(material.Restrictions.OutboundData, Is.EqualTo(MAILBOX));
            Assert.That(this.thread.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH), "The run read its beginning.");
        }
    }

    /// <summary>
    /// The model may have asked the tool about something internal, and the result repeats it.
    /// </summary>
    [Test]
    public async Task AMaterialDemandsWhatTheRunDemandedBefore()
    {
        this.thread.RequireRestrictions(new ChatRestrictions(ConfidenceLevel.HIGH, DataSourceSecurity.SELF_HOSTED, MAILBOX, []).WithWebAddressesWrittenByModelIn("See https://example.org/made-up."));
        await this.CallOnceAsync(new() { TextContent = LongText(), RequiredProviderConfidence = ConfidenceLevel.LOW });

        var material = await this.FindMaterialAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(material.Restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(material.Restrictions.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(material.Restrictions.OutboundData, Is.EqualTo(MAILBOX));
            Assert.That(material.Restrictions.WebAddressesWrittenByModels, Is.EqualTo(new[] { "https://example.org:443/made-up" }));
        }
    }

    [Test]
    public async Task WithoutItsSessionTheModelGetsEverything()
    {
        await this.storage.DeleteSessionAsync(this.session.Key);
        var text = LongText();
        var run = await this.CallOnceAsync(new() { TextContent = text });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Results.Single().Content, Is.EqualTo(text));
            Assert.That(Directory.Exists(this.storage.GetSessionDirectory(this.session.Key)), Is.False);
        }
    }
}