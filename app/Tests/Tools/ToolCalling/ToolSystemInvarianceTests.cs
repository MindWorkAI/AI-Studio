using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.SemanticSearch;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.SearXNG;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.Staan;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.Tavily;

using Microsoft.Extensions.Logging.Abstractions;

using SharedTools.Text;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Holds what the tools of the app look like to the registry, to the people who select them, and to the model.
/// </summary>
/// <remarks>
/// These tests state nothing about what is right. They state what the code answers today, so that
/// rebuilding the tool system cannot change a definition, the catalog, or the instructions in the
/// system prompt by accident: every difference shows up here and has to be either a mistake or a
/// decision somebody wrote down.<br/><br/>
/// When a diff appears, read it before touching anything. If every line of it is wanted, delete the
/// snapshot, run this test once to write it anew, and commit the new file together with the change
/// that caused it.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSystemInvarianceTests : ToolRegistryTestBase
{
    /// <summary>
    /// The directory this source file lives in, filled in by the compiler.
    /// </summary>
    /// <remarks>
    /// The snapshot is read from the source tree, not from the build output. It is a file somebody
    /// reviews and commits, so the test has to fail against the file in the working copy rather
    /// than against a stale copy next to the assembly.
    /// </remarks>
    private static readonly string DIRECTORY = ResolveDirectory();

    /// <summary>
    /// Where the snapshot is kept.
    /// </summary>
    private static readonly string FILE_PATH = Path.Combine(DIRECTORY, "ToolSystemSnapshot.txt");

    /// <summary>
    /// Where a mismatching snapshot is written for comparison in the IDE.
    /// </summary>
    private static readonly string ACTUAL_FILE_PATH = Path.Combine(DIRECTORY, "ToolSystemSnapshot.actual.txt");

    /// <summary>
    /// The optional choices whose empty value means something of its own, which their descriptions explain, so that
    /// they name no default: the preferred search service, without which the services are asked in a fixed order, and
    /// the safe search policy, without which every search service applies its own.
    /// </summary>
    private static readonly string[] CHOICES_WITHOUT_DEFAULT = ["web_search.primaryBackend", "web_search.defaultSafeSearch"];

    /// <summary>
    /// The keywords which a schema may use anywhere in strict mode at Anthropic, whatever their value.
    /// </summary>
    /// <remarks>
    /// From https://platform.claude.com/docs/en/build-with-claude/structured-outputs/schema-rules, read on 2026-12-26.
    /// Anthropic refuses a request with, e.g., minimum, maxItems, or oneOf in a strict schema.
    /// </remarks>
    private static readonly string[] STRICT_SCHEMA_KEYWORDS = ["type", "description", "enum", "const", "default", "properties", "required", "additionalProperties", "items", "anyOf", "allOf", "$ref", "$defs", "pattern", "format"];

    [Test]
    public async Task TheToolsOfTheAppStillLookAsTheSnapshotRecorded()
    {
        var recorded = File.Exists(FILE_PATH) ? (await File.ReadAllTextAsync(FILE_PATH)).ReplaceLineEndings("\n") : null;
        var current = await this.RenderAsync();

        if (recorded is null)
        {
            await File.WriteAllTextAsync(FILE_PATH, current);
            Assert.Fail($"There was no snapshot yet, so one was written to {FILE_PATH}. Read it and commit it, then this test turns green.");
            return;
        }

        if (recorded == current)
        {
            //
            // A leftover file from an earlier failure would otherwise sit in the working tree and
            // get committed by somebody who did not notice it:
            //
            File.Delete(ACTUAL_FILE_PATH);
            return;
        }

        await File.WriteAllTextAsync(ACTUAL_FILE_PATH, current);
        Assert.Fail($"The tools of the app changed. Compare {FILE_PATH} with {ACTUAL_FILE_PATH}.");
    }

    /// <summary>
    /// Checks that every tool of the app says in sentences what a call is about to do.
    /// </summary>
    /// <remarks>
    /// The default of IToolImplementation.DescribeCallAsync describes nothing, and the confirmation then lists the
    /// arguments as the model wrote them, which suits a tool from a plugin but nobody who has to decide about a call
    /// of the app. The test looks at the assembly instead of the list above, so a new tool cannot slip past it.
    /// </remarks>
    [Test]
    public void EveryToolOfTheAppDescribesItsCalls()
    {
        var interfaceMethod = typeof(IToolImplementation).GetMethod(nameof(IToolImplementation.DescribeCallAsync))!;
        var tools = typeof(IToolImplementation).Assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IToolImplementation).IsAssignableFrom(type)).ToList();
        var toolsWithoutDescription = tools.Where(type =>
        {
            var map = type.GetInterfaceMap(typeof(IToolImplementation));
            var index = Array.IndexOf(map.InterfaceMethods, interfaceMethod);
            return map.TargetMethods[index].DeclaringType != type;
        }).Select(type => type.Name).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tools, Has.Count.GreaterThanOrEqualTo(9), "The app has at least the nine tools of the snapshot.");
            Assert.That(toolsWithoutDescription, Is.Empty, "Every tool of the app implements DescribeCallAsync itself.");
        }
    }

    /// <summary>
    /// Checks that no collection holds a tool which asks in every mode next to one which follows the mode.
    /// </summary>
    /// <remarks>
    /// The user allows a tool which asks in every mode for the chat by itself, see ChatThread.ApprovedToolIds, but any
    /// other tool with its whole collection. Next to each other in one collection, an allowance for the second would
    /// let the first run without asking, e.g., read the files of the user after they allowed something harmless.
    /// </remarks>
    [Test]
    public void NoCollectionMixesToolsWhichAlwaysAskWithToolsWhichFollowTheMode()
    {
        var requirementByToolId = this.CreateTools(null!).ToDictionary(tool => tool.GetDefinition().Id, tool => tool.ApprovalRequirement, StringComparer.Ordinal);
        var mixedCollections = CreateCollections()
            .Select(collection => collection.GetDefinition())
            .Where(collection => Holds(collection, ToolApprovalRequirement.ALWAYS) && Holds(collection, ToolApprovalRequirement.BY_MODE))
            .Select(collection => collection.Id)
            .ToList();

        Assert.That(mixedCollections, Is.Empty, "An allowance for the chat of a tool which follows the mode would hold for a tool which always asks as well.");
        return;

        bool Holds(ToolCollectionDefinition collection, ToolApprovalRequirement requirement) =>
            collection.ToolIds.Any(toolId => requirementByToolId.TryGetValue(toolId, out var toolRequirement) && toolRequirement == requirement);
    }

    /// <summary>
    /// Whoever leaves an optional choice empty follows its default, and the settings dialog names it in the empty
    /// entry, e.g., "Default (Off)", instead of "Not set", which reads as if nothing applied at all.
    /// </summary>
    [Test]
    public void EveryOptionalChoiceOfTheAppNamesItsDefaultAmongItsOptions()
    {
        var choicesWithoutDefault = new List<string>();
        var defaultsOutsideTheOptions = new List<string>();
        var exceptionsWithDefault = new List<string>();
        foreach (var tool in this.CreateTools(null!))
        {
            var definition = tool.GetDefinition();
            foreach (var (fieldName, field) in definition.SettingsSchema.Properties)
            {
                var options = field.GetOptions();
                if (options.Count == 0 || definition.SettingsSchema.Required.Contains(fieldName))
                    continue;

                var key = $"{definition.Id}.{fieldName}";
                var defaultValue = tool.GetSettingsFieldDefaultValue(fieldName, field);
                if (CHOICES_WITHOUT_DEFAULT.Contains(key))
                {
                    if (defaultValue is not null)
                        exceptionsWithDefault.Add(key);
                }
                else if (string.IsNullOrWhiteSpace(defaultValue))
                    choicesWithoutDefault.Add(key);
                else if (options.All(option => !string.Equals(option.Value, defaultValue, StringComparison.Ordinal)))
                    defaultsOutsideTheOptions.Add($"{key} = {defaultValue}");
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choicesWithoutDefault, Is.Empty, "Name the default in GetSettingsFieldDefaultValue, or add the choice to CHOICES_WITHOUT_DEFAULT when its empty value means something of its own.");
            Assert.That(defaultsOutsideTheOptions, Is.Empty, "The dialog finds the default by the value of its option.");
            Assert.That(exceptionsWithDefault, Is.Empty, "A choice which names a default no longer belongs into CHOICES_WITHOUT_DEFAULT.");
        }
    }

    /// <summary>
    /// Checks that Claude answers no matter how many tools somebody selects.
    /// </summary>
    /// <remarks>
    /// All tools together have more optional parameters than Claude up to version 5.5 allows in strict mode, see
    /// AnthropicStrictToolBudget. Each tool has to fit by itself, though: one which does not would never be strict.
    /// </remarks>
    [Test]
    public void AllToolsOfTheAppTogetherStayWithinTheLimitsOfClaude()
    {
        var limits = LLMProviders.ANTHROPIC.GetModelProfile(new Model("claude-opus-5-5", null)).StrictTools;
        var tools = this.CreateTools(null!).Select(tool => ProviderToolAdapters.ToAnthropicTool(tool.GetDefinition())).ToList();
        var offeredTools = AnthropicStrictToolBudget.Apply(tools, limits);
        var toolsTooLargeAlone = tools.Where(tool => tool.Strict && !StrictToolUsage.Of(tool.InputSchema).FitsInto(limits)).Select(tool => tool.Name).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limits.IsKnown, Is.True);
            Assert.That(UsageOf(tools).FitsInto(limits), Is.False, "Without the budget, Anthropic refuses this request.");
            Assert.That(UsageOf(offeredTools).FitsInto(limits), Is.True);
            Assert.That(offeredTools.Select(tool => tool.Name), Is.EqualTo(tools.Select(tool => tool.Name)), "Every tool still goes out.");
            Assert.That(toolsTooLargeAlone, Is.Empty, "Give the tool fewer optional parameters.");
        }

        return;

        StrictToolUsage UsageOf(IEnumerable<AnthropicTool> request) => request.Where(tool => tool.Strict).Aggregate(StrictToolUsage.NONE, (usage, tool) => usage + StrictToolUsage.Of(tool.InputSchema));
    }

    /// <summary>
    /// Checks that every strict tool of the app has a schema which strict mode accepts at Anthropic.
    /// </summary>
    /// <remarks>
    /// One keyword it does not know is enough for Anthropic to refuse the whole request. Claude up to version 5.5 may
    /// also skip an optional parameter which stands before a required one, so the optional ones come last.
    /// </remarks>
    [Test]
    public void EveryStrictToolOfTheAppHasASchemaWhichAnthropicAccepts()
    {
        var unsupportedKeywords = new List<string>();
        var optionalBeforeRequired = new List<string>();
        foreach (var function in this.CreateTools(null!).Select(tool => tool.GetDefinition().Function).Where(function => function.Strict))
            Inspect(function.Name, function.Parameters);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unsupportedKeywords, Is.Empty, "Say it in the description instead, and check the value in the tool.");
            Assert.That(optionalBeforeRequired, Is.Empty, "Put the required parameters first.");
        }

        return;

        void Inspect(string path, JsonElement schema)
        {
            unsupportedKeywords.AddRange(schema.EnumerateObject().Select(keyword => keyword.Name).Except(STRICT_SCHEMA_KEYWORDS).Select(keyword => $"{path}: {keyword}"));
            if (schema.TryGetProperty("items", out var items))
                Inspect($"{path}[]", items);

            if (!schema.TryGetProperty("properties", out var properties))
                return;

            var requiredNames = schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()).ToHashSet();
            var lastRequired = properties.EnumerateObject().Select(parameter => parameter.Name).LastOrDefault(requiredNames.Contains);
            optionalBeforeRequired.AddRange(properties.EnumerateObject().Select(parameter => parameter.Name).TakeWhile(name => lastRequired is not null && name != lastRequired).Where(name => !requiredNames.Contains(name)).Select(name => $"{path}.{name}"));
            foreach (var parameter in properties.EnumerateObject())
                Inspect($"{path}.{parameter.Name}", parameter.Value);
        }
    }

    /// <summary>
    /// The tools of the app, as Program.cs registers them.
    /// </summary>
    /// <param name="toolSettingsService">The settings service the tools which read settings of others ask.</param>
    private IToolImplementation[] CreateTools(ToolSettingsService toolSettingsService)
    {
        var retrievalService = new MailboxRetrievalService(this.SettingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance);
        var computationService = new MathComputationService(NullLogger<MathComputationService>.Instance);
        return
        [
            new ReadWebPageTool(null!, null!, toolSettingsService, NullLogger<ReadWebPageTool>.Instance),
            new ConfluenceSearchTool(null!, null!, toolSettingsService, null!),
            new WebSearchTool([new SearXNGSearchBackend(), new StaanSearchBackend(), new TavilySearchBackend()], null!, null!, NullLogger<WebSearchTool>.Instance),
            new SemanticSearchTool(this.SettingsManager, null!, null!, null!, NullLogger<SemanticSearchTool>.Instance),
            new AskAboutAttachedImageTool(null!, null!, null!, NullLogger<AskAboutAttachedImageTool>.Instance),
            new SearchMailsTool(this.SettingsManager, retrievalService, null!, null!, NullLogger<SearchMailsTool>.Instance),
            new ReadMailTool(this.SettingsManager, retrievalService, null!, NullLogger<ReadMailTool>.Instance),
            new CountMailsTool(this.SettingsManager, retrievalService, null!, null!, NullLogger<CountMailsTool>.Instance),
            new CalculateTool(computationService),
            new ComputeSymbolicallyTool(computationService),
            new FindFilesTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, NullLogger<FindFilesTool>.Instance),
            new GetFileOutlineTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<GetFileOutlineTool>.Instance),
            new ReadFileTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<ReadFileTool>.Instance),
            new SearchInFileTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<SearchInFileTool>.Instance),
            new ReadImageTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), this.SettingsManager, null!, null!, null!, NullLogger<ReadImageTool>.Instance),
            new TranscribeMediaTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<TranscribeMediaTool>.Instance),
            new WriteFileTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), NullLogger<WriteFileTool>.Instance),
            new CreateDocumentTool(null!, toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<CreateDocumentTool>.Instance),
            new CreateTableTool(this.SettingsManager, toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, NullLogger<CreateTableTool>.Instance),
            new DescribeDocumentTemplateTool(this.SettingsManager, null!, NullLogger<DescribeDocumentTemplateTool>.Instance),
        ];
    }

    /// <summary>
    /// The collections of the app, as Program.cs registers them.
    /// </summary>
    private static IToolCollection[] CreateCollections() => [new MailboxToolCollection(), new MathematicsToolCollection(), new FilesToolCollection(), new FileWritingToolCollection()];

    /// <summary>
    /// Builds a registry from all tools and collections of the app, as Program.cs registers them, and renders what it knows.
    /// </summary>
    private async Task<string> RenderAsync()
    {
        //
        // Every tool of a preview feature exists only while its preview is switched on, and the
        // snapshot is meant to hold all of them:
        //
        var enabledPreviewFeatures = this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures;
        enabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        enabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);

        //
        // The runtime of the test answers every question about a secret with "not found", as for
        // somebody who never stored one, so the catalog can ask whether the settings are complete:
        //
        using var runtime = new FakeRuntime("unused");
        using var rustService = new RustService(runtime);
        rustService.SetLogger(NullLogger<RustService>.Instance);
        var toolSettingsService = new ToolSettingsService(this.SettingsManager, rustService, NullLogger<ToolSettingsService>.Instance);

        var tools = this.CreateTools(toolSettingsService);
        var registry = new ToolRegistry([new CodeToolSource(tools, CreateCollections())], this.SettingsManager, toolSettingsService, NullLogger<ToolRegistry>.Instance);

        var text = new StringBuilder();
        text.AppendLineLF("# What the tool system knows about the tools of the app, for every tool and collection.");
        text.AppendLineLF("#");
        text.AppendLineLF("# Generated by ToolSystemInvarianceTests. Do not edit by hand: delete the file and run the");
        text.AppendLineLF("# test to write it anew, then read the diff.");
        text.AppendLineLF();

        var definitions = registry.GetAllDefinitions();
        text.AppendLineLF("## Definitions");
        foreach (var definition in definitions)
            RenderDefinition(text, definition, registry.GetCollectionId(definition.Id), registry.GetImplementation(definition.ImplementationKey)!);

        text.AppendLineLF("## Definitions per component");
        foreach (var component in Enum.GetValues<AIStudio.Tools.Components>())
            text.AppendLineLF($"{component}: {string.Join(", ", registry.GetDefinitionsForComponent(component).Select(definition => definition.Id))}");

        text.AppendLineLF();
        text.AppendLineLF("## Catalog of all definitions");
        foreach (var item in await registry.GetCatalogAsync(definitions))
            RenderCatalogItem(text, item);

        text.AppendLineLF("## Catalog of the chat");
        text.AppendLineLF(string.Join(", ", (await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT)).Select(item => item.Id)));
        text.AppendLineLF();

        text.AppendLineLF("## Tool usage instructions of all definitions");
        text.AppendLineLF(ToolSelectionRules.BuildToolPolicyPrompt(definitions));

        return text.ToString().ReplaceLineEndings("\n");
    }

    private static void RenderDefinition(StringBuilder text, ToolDefinition definition, string collectionId, IToolImplementation implementation)
    {
        text.AppendLineLF($"### {definition.Id}");
        text.AppendLineLF($"schema version: {definition.SchemaVersion}");
        text.AppendLineLF($"implementation key: {definition.ImplementationKey}");
        text.AppendLineLF($"collection: {collectionId}");
        text.AppendLineLF($"settings owner: {ToolSettingsService.GetSettingsOwnerId(definition)}");
        text.AppendLineLF($"activation: {definition.Activation}");
        text.AppendLineLF($"minimum provider confidence: {definition.MinimumProviderConfidence}");
        text.AppendLineLF($"visible in: chat={definition.VisibleIn.Chat}, assistants={definition.VisibleIn.Assistants}, allowed=[{string.Join(", ", definition.VisibleIn.AllowedComponents)}], denied=[{string.Join(", ", definition.VisibleIn.DeniedComponents)}]");
        text.AppendLineLF($"function: {definition.Function.Name}, strict={definition.Function.Strict}");
        text.AppendLineLF($"function description: {definition.Function.DescriptionForLLM}");
        text.AppendLineLF($"function parameters: {definition.Function.Parameters.GetRawText()}");
        text.AppendLineLF($"settings schema: type={definition.SettingsSchema.Type}, required=[{string.Join(", ", definition.SettingsSchema.Required.Order(StringComparer.Ordinal))}]");
        foreach (var (fieldName, field) in definition.SettingsSchema.Properties.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            text.AppendLineLF($"- {fieldName}: type={field.Type}, title={field.Title}, group={field.Group}, secret={field.Secret}, api key={field.IsAPIKey}, exclusion list={field.IsFileExclusionList}, folder list={field.IsFolderList}, folder={field.IsFolder}, option source={field.OptionSource}, enum=[{string.Join(", ", field.EnumValues)}], description={field.Description}");

        //
        // How the executor runs the tool. A time limit on a tool which streams data would end a slow
        // download that still makes progress, see "Time Limits" in documentation/Tools.md:
        //
        text.AppendLineLF($"result filtering: {implementation.ResultFiltering}, execution timeout: {implementation.ExecutionTimeout?.ToString() ?? "none"}");
        text.AppendLineLF($"outbound data: {implementation.OutboundData}, enforces outbound data restriction: {implementation.EnforcesOutboundDataRestriction}, approval requirement: {implementation.ApprovalRequirement}");

        text.AppendLineLF("system prompt instructions:");
        text.AppendLineLF(definition.SystemPromptInstructions);
        text.AppendLineLF();
    }

    private static void RenderCatalogItem(StringBuilder text, ToolCatalogItem item)
    {
        text.AppendLineLF($"### {item.Id}");
        text.AppendLineLF($"display name: {item.DisplayName}");
        text.AppendLineLF($"icon: {item.Icon}");
        text.AppendLineLF($"description: {item.Description}");
        text.AppendLineLF($"description for the LLM: {item.DescriptionForLLM}");
        text.AppendLineLF($"tools: {string.Join(", ", item.Tools.Select(tool => tool.Definition.Id))}");
        text.AppendLineLF($"configured: {item.ConfigurationState.IsConfigured}, missing=[{string.Join(", ", item.ConfigurationState.MissingRequiredFields)}], message={item.ConfigurationState.Message}");
        text.AppendLineLF($"switch-off reason: {item.SwitchOffReason}");
        text.AppendLineLF($"minimum provider confidence: {item.MinimumProviderConfidence}");
        text.AppendLineLF($"per-source confidence: {item.PerSourceConfidence?.Name ?? "none"}, shown instead of the minimum: {item.IsConfidenceSetPerSource}");
        text.AppendLineLF($"approval need: {item.ApprovalNeed.Need}, source={item.ApprovalNeed.Source}, may require approval: {item.MayRequireApproval}, asks in every mode: {item.AsksInEveryMode}");
        text.AppendLineLF();
    }

    private static string ResolveDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetDirectoryName(sourceFilePath)!;
}