using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Tells the model which placeholders a document template holds, so that it can fill the template when it creates a document.
/// </summary>
/// <remarks>
/// Nobody selects the tool. It offers itself next to the tool which creates documents, as long as there is a template to
/// fill, see ToolActivation.CONTEXT. It stands outside of the collection of that tool: it only reads, so it follows the
/// mode of the confirmations, while every tool of the collection asks whatever the mode says.<br/><br/>
///
/// What the placeholders mean, AI Studio knows itself, see PlaceholderCatalog. From the file, the model learns only the
/// names of the placeholders which AI Studio cannot fill, e.g., because of a typing error. Whoever made the template
/// chose them, so they pass the filter.
/// </remarks>
public sealed class DescribeDocumentTemplateTool(SettingsManager settingsManager, PromptInjectionGuardService guardService, ILogger<DescribeDocumentTemplateTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DescribeDocumentTemplateTool).Namespace, nameof(DescribeDocumentTemplateTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(DescribeDocumentTemplateTool).Namespace, nameof(DescribeDocumentTemplateTool));

    /// <summary>
    /// How many placeholders which AI Studio cannot fill the model reads about.
    /// </summary>
    /// <remarks>
    /// A template made for another program may hold hundreds of expressions in double braces.
    /// </remarks>
    private const int MAX_UNUSABLE_PLACEHOLDERS = 20;

    private const string SYSTEM_PROMPT_INSTRUCTIONS =
        """
        Use `describe_document_template` before you fill a document template with `create_document` for the first time in this chat. It tells which placeholders the template holds and what belongs into each one.
        - When `is_prepared` is true, the placeholders say where the text of the document goes, and you fill them yourself.
        - When `is_prepared` is false, AI Studio finds out itself where the text goes. The placeholders then only tell which facts the text should state, e.g., a date or a recipient.
        - The `type` of a placeholder says what it takes: `text` one line, `lines` several lines, `list` one entry per line, `date` a date such as 2026-09-01, `time` a time of day such as 14:30, `number` a number or an amount, and `content` Markdown. AI Studio fills those of the type `generated` itself.
        - The `rows` are rows of a table which repeat for each entry, e.g., for each agenda item.
        - AI Studio leaves the `unusable_placeholders` as they are. Tell the user about them when they matter for the document, since only the author of the template can correct them.
        """;

    public string ImplementationKey => ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID,

        // Where the tool which creates documents runs:
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT, Components.AGENT_MODE],
        },

        Activation = ToolActivation.CONTEXT,

        // It appears only next to the tool which creates documents, whose collection demands enough of the provider:
        MinimumProviderConfidence = ConfidenceLevel.NONE,

        SystemPromptInstructions = SYSTEM_PROMPT_INSTRUCTIONS,
        Function = new()
        {
            Name = ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID,
            DescriptionForLLM = "List the placeholders of a document template of the user, with what belongs into each one, so that `create_document` can fill the template.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredString(FillableDocumentTemplates.TEMPLATE_ARGUMENT, "The name of the document template, exactly as the description of `create_document` lists it.")
                .Build(),
        },
    };

    /// <inheritdoc />
    /// <remarks>
    /// Stays out of the request without a template to fill, and without the tool which fills it.
    /// </remarks>
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(context.MayOffer(ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID) && FillableDocumentTemplates.Of(settingsManager).Count > 0 ? definition.Function : null);

    public string Icon => AppIcons.DOCUMENT_TEMPLATE_PLACEHOLDERS;

    // The names of the placeholders which AI Studio does not know come from the file:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // AI Studio reads the template itself:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // The trace shows which template the model asked about:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Describe Document Template");

    public string GetDescription() => TA("Lets the AI read which placeholders your document templates hold, so that it can fill them when it creates a document.");

    /// <inheritdoc />
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var template = this.ReadRequest(arguments);
        return ValueTask.FromResult<ToolCallDescription?>(new([new(TB("The AI wants to know which placeholders the document template '{0}' holds."), [ToolCallValue.Of(template.Name)])]));
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var template = this.ReadRequest(arguments);
        var found = await FillableDocumentTemplates.ReadAsync(template, documentTemplate => DocumentTemplatePlaceholderCheck.ReadAsync(documentTemplate, logger, token), logger);
        var result = new JsonObject
        {
            [FillableDocumentTemplates.TEMPLATE_ARGUMENT] = template.Name,
            ["format"] = "docx",
            ["is_prepared"] = found.PlacesTheContent is true,
            ["placeholders"] = ListOf(found.Placeholders.Where(placeholder => PlaceholderCatalog.CollectionOf(placeholder.Name) is null)),
        };

        var rows = found.Placeholders
            .GroupBy(placeholder => PlaceholderCatalog.CollectionOf(placeholder.Name), StringComparer.Ordinal)
            .Where(group => group.Key is not null)
            .Select(group => new JsonObject { ["entry"] = group.Key, ["placeholders"] = ListOf(group) })
            .ToList();

        if (rows.Count > 0)
            result["rows"] = new JsonArray([..rows]);

        if (found.Issues.Count > 0)
            await this.AddUnusablePlaceholdersAsync(result, template, found.Issues, context);

        logger.LogInformation("Described a document template for the AI. ToolCallId={ToolCallId}, IsPrepared={IsPrepared}, PlaceholderCount={PlaceholderCount}, IssueCount={IssueCount}", context.ToolCallId, found.PlacesTheContent, found.Placeholders.Count, found.Issues.Count);
        return new() { JsonContent = result };
    }

    private NamedDocumentTemplate ReadRequest(JsonElement arguments) => FillableDocumentTemplates.Get(FillableDocumentTemplates.Of(settingsManager), ToolArgumentReader.ReadRequiredString(arguments, FillableDocumentTemplates.TEMPLATE_ARGUMENT));

    private static JsonArray ListOf(IEnumerable<TemplatePlaceholder> placeholders) => new([..placeholders.Select(placeholder => new JsonObject
    {
        ["name"] = placeholder.Name,
        ["type"] = TypeOf(placeholder.Kind),
        ["description"] = placeholder.Description,
    })]);

    /// <summary>
    /// How the instructions of the tool name a kind of value.
    /// </summary>
    private static string TypeOf(TemplatePlaceholderKind kind) => kind switch
    {
        TemplatePlaceholderKind.LINES => "lines",
        TemplatePlaceholderKind.LIST => "list",
        TemplatePlaceholderKind.DATE => "date",
        TemplatePlaceholderKind.TIME => "time",
        TemplatePlaceholderKind.NUMBER => "number",
        TemplatePlaceholderKind.CONTENT => "content",
        TemplatePlaceholderKind.GENERATED => "generated",

        _ => "text",
    };

    /// <summary>
    /// Adds the placeholders which AI Studio cannot fill, with their names filtered.
    /// </summary>
    /// <remarks>
    /// The names are texts of the template, which an organization may keep from providers below the minimum of the AI
    /// task which analyzes templates, see DocumentTemplateFillingService.RestrictionsOf. Such a provider learns only why
    /// AI Studio cannot fill them.
    /// </remarks>
    private async Task AddUnusablePlaceholdersAsync(JsonObject result, NamedDocumentTemplate template, IReadOnlyList<PlaceholderIssue> issues, ToolExecutionContext context)
    {
        var differentIssues = issues.Distinct().ToList();
        var listed = differentIssues.Take(MAX_UNUSABLE_PLACEHOLDERS).ToList();
        var mayReadNames = ToolSelectionRules.IsProviderConfidenceAllowed(context.ProviderConfidence, DocumentStructureAnalysisOperation.GetProviderSettings(settingsManager).MinimumConfidence);
        IReadOnlyList<string> names = [];
        if (mayReadNames)
        {
            var source = PromptInjectionSource.FileContent(template.Template.FilePath);
            names = await guardService.SanitizeAsync(listed.Select(issue => PromptInjectionText.OfName(issue.Name, source)).ToList(), context.PromptInjectionScope);
        }

        result["unusable_placeholders"] = new JsonArray([..listed.Select((issue, index) =>
        {
            var entry = new JsonObject();
            if (mayReadNames)
                entry["name"] = names[index];

            entry["place"] = issue.PlaceDescription;
            entry["reason"] = issue.Kind.Description;
            return entry;
        })]);

        if (differentIssues.Count > listed.Count)
            result["unusable_placeholder_count"] = differentIssues.Count;
    }
}