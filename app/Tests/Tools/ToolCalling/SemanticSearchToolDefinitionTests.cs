using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.RAG;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.SemanticSearch;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that the registry takes the definition of Semantic Search the way it is meant.
/// </summary>
/// <remarks>
/// The registry drops a definition it cannot accept with no more than a warning in the log. For
/// Semantic Search, that would quietly bring back the classic RAG process in every chat. The tool
/// is offered without anybody selecting it, and only where there are data sources to search: in a
/// chat, including the chats of a comparison series, and in every assistant which offers data
/// sources, never in another one, and only when the user lets the model search them itself.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class SemanticSearchToolDefinitionTests : ToolRegistryTestBase
{
    [Test]
    public async Task AChatIsOfferedTheToolWithoutSelectingIt()
    {
        var registry = this.CreateRegistry(new TestTool(Tool().GetDefinition()));

        var runnableTools = await registry.GetRunnableToolsAsync(this.ContextFor(ToolCapableProvider()), [], mayRunTools: true);

        Assert.That(runnableTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID }));
    }

    [Test]
    public async Task AnAssistantWithoutDataSourcesIsNeverOfferedTheTool()
    {
        var registry = this.CreateRegistry(new TestTool(Tool().GetDefinition()));

        var runnableTools = await registry.GetRunnableToolsAsync(this.AssistantContext(AIStudio.Tools.Components.LOG_VIEWER_ASSISTANT), [ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID], mayRunTools: true);

        Assert.That(runnableTools, Is.Empty, "An assistant which offers no data sources has none to search, even when something names the tool.");
    }

    [Test]
    public async Task EveryAssistantWithDataSourcesIsOfferedTheToolWithoutSelectingIt()
    {
        var registry = this.CreateRegistry(new TestTool(Tool().GetDefinition()));

        using (Assert.EnterMultipleScope())
        {
            foreach (var component in AssistantDataSourceFactoryDefaults.SupportedComponents)
            {
                var runnableTools = await registry.GetRunnableToolsAsync(this.AssistantContext(component), [], mayRunTools: true);
                Assert.That(runnableTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID }), component.ToString());
            }
        }
    }

    /// <summary>
    /// Checks that an assistant whose tool selection is hidden is still offered the tool.
    /// </summary>
    /// <remarks>
    /// Nobody selects the tool; it follows the data source selection, which the user sees whether the tool selection
    /// is visible or not. The selected tools still stay out.
    /// </remarks>
    [Test]
    public async Task AnAssistantWithAHiddenToolSelectionIsOfferedOnlyTheTool()
    {
        var registry = this.CreateRegistry(new TestTool(Tool().GetDefinition()), new TestTool(Definition()));

        var runnableTools = await registry.GetRunnableToolsAsync(this.AssistantContext(AIStudio.Tools.Components.TEXT_SUMMARIZER_ASSISTANT), [TOOL_ID], mayRunTools: false);

        Assert.That(runnableTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID }), "What the user cannot select, the assistant does not use; Semantic Search is no selection.");
    }

    [Test]
    public async Task AComparisonSeriesIsOfferedTheToolWithoutSelectingIt()
    {
        var registry = this.CreateRegistry(new TestTool(Tool().GetDefinition()));
        var provider = ToolCapableProvider();
        var context = new ToolResolutionContext
        {
            Provider = provider,
            Component = AIStudio.Tools.Components.MODEL_COMPARISON_ASSISTANT,
            ProviderConfidence = provider.UsedLLMProvider.GetConfidence(this.SettingsManager).Level,
            ChatThread = new ChatThread(),
        };

        var runnableTools = await registry.GetRunnableToolsAsync(context, [], mayRunTools: true);

        Assert.That(runnableTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID }), "The chats of a comparison series are chats, and the user chose their data sources.");
    }

    /// <summary>
    /// Checks that the Answer Test of the Model Comparison assistant offers no data source, though it runs as the same
    /// component as the comparison series.
    /// </summary>
    /// <remarks>
    /// Its chats keep the data source options of a new chat thread, which switch the data sources off. The preview of
    /// the data sources is on, so that the test does not pass because of it.
    /// </remarks>
    [Test]
    public async Task TheAnswerTestOffersNoDataSource()
    {
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        var provider = ToolCapableProvider();
        var context = new ToolResolutionContext
        {
            Provider = provider,
            Component = AIStudio.Tools.Components.MODEL_COMPARISON_ASSISTANT,
            ProviderConfidence = provider.UsedLLMProvider.GetConfidence(this.SettingsManager).Level,
            ChatThread = new ChatThread(),
        };

        // Switched-off data sources decide before any data source is checked, so the tool needs no other of its services:
        var tool = new SemanticSearchTool(this.SettingsManager, null!, null!, null!, null!);
        var function = await tool.ResolveFunctionAsync(tool.GetDefinition(), context);

        Assert.That(function, Is.Null, "Both models of the Answer Test receive the request alone.");
    }

    [Test]
    public async Task AChatWhichSearchesWithEveryMessageIsNotOfferedTheTool()
    {
        var provider = ToolCapableProvider();
        var options = new DataSourceOptions
        {
            DisableDataSources = false,
            AutomaticDataSourceSelection = true,
            RetrievalMode = DataSourceRetrievalMode.EVERY_MESSAGE,
        };

        // A chat gets its options as a copy of the chat defaults or of its template, so the copy has to keep the choice:
        var context = new ToolResolutionContext
        {
            Provider = provider,
            Component = AIStudio.Tools.Components.CHAT,
            ProviderConfidence = provider.UsedLLMProvider.GetConfidence(this.SettingsManager).Level,
            ChatThread = new ChatThread { DataSourceOptions = options.CreateCopy() },
        };

        // The choice decides before any data source is checked, so the tool needs none of its services:
        var function = await Tool().ResolveFunctionAsync(Tool().GetDefinition(), context);

        Assert.That(function, Is.Null, "When AI Studio searches with every message, the model must not search a second time.");
    }

    // Stating its definition needs none of the services the tool searches with. The test tool
    // around it offers the function as registered, since resolving it asks those services:
    private static SemanticSearchTool Tool() => new(null!, null!, null!, null!, null!);

    private ToolResolutionContext AssistantContext(AIStudio.Tools.Components component)
    {
        var provider = ToolCapableProvider();
        return new()
        {
            Provider = provider,
            Component = component,
            ProviderConfidence = provider.UsedLLMProvider.GetConfidence(this.SettingsManager).Level,
            ChatThread = new ChatThread(),
        };
    }
}