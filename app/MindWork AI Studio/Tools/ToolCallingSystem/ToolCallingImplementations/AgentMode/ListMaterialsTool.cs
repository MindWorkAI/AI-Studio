using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Agents.Sessions;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// Lets a run of an agent team see which materials its session has.
/// </summary>
/// <remarks>
/// Seeing the list binds the run to nothing. Therefore, a material which demands more than the run does so far appears in
/// a number only: already its title may tell what a mail is about.
/// </remarks>
/// <param name="settingsManager">The settings, which say whether the agent team is switched on.</param>
/// <param name="materialStore">The materials of the sessions.</param>
/// <param name="guardService">The filter for prompt injections.</param>
public sealed class ListMaterialsTool(SettingsManager settingsManager, AgentMaterialStore materialStore, PromptInjectionGuardService guardService) : AgentControlTool(settingsManager)
{
    private const string PAGE_ARGUMENT = "page";

    /// <summary>
    /// How many materials a call returns at most.
    /// </summary>
    internal const int PAGE_SIZE = 30;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ListMaterialsTool).Namespace, nameof(ListMaterialsTool));

    /// <inheritdoc />
    protected override string ToolId => ToolSelectionRules.LIST_MATERIALS_TOOL_ID;

    /// <inheritdoc />
    protected override string DescriptionForModel => "List the materials of this task, the latest first: the long texts which the agents of the team read or wrote so far, each with its ID, its title, and a summary.";

    /// <inheritdoc />
    protected override string Instructions =>
        $"""
        Use `list_materials` to see what the team has collected so far, before you look for the same again. Read the text of a material with `{ToolSelectionRules.READ_MATERIAL_TOOL_ID}`.
        - `material_count` counts the materials you can see. When `has_more` is true, the next `page` holds older ones.
        - `withheld_count` counts materials with confidential content, of which you learn nothing here. Do not look for them. Whoever wants you to use one names its ID.
        """;

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder Parameters => ToolParameterSchemaBuilder.Create()
        .RequiredInteger(PAGE_ARGUMENT, $"The page of the list, counted from 1. A page holds {PAGE_SIZE} materials, and page 1 the latest ones.");

    /// <inheritdoc />
    public override string Icon => AppIcons.TOOL_LIST_MATERIALS;

    /// <inheritdoc />
    /// <remarks>
    /// As for the text of a material, see ReadMaterialTool.
    /// </remarks>
    public override ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    /// <inheritdoc />
    public override string GetDisplayName() => TB("List Materials");

    /// <inheritdoc />
    public override string GetDescription() => TB("Lets an agent see which long texts the agents of its team have collected or written for the task so far.");

    /// <inheritdoc />
    public override ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        GetRun(context.ChatThread);
        var page = ToolArgumentReader.ReadRequiredPositiveInt(arguments, PAGE_ARGUMENT);
        return ValueTask.FromResult<ToolCallDescription?>(new([new(TB("The AI wants to see page {0} of the list of the materials of this task."), [ToolCallValue.Of(page)])]));
    }

    /// <inheritdoc />
    public override async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var run = GetRun(context.ChatThread);
        var page = ToolArgumentReader.ReadRequiredPositiveInt(arguments, PAGE_ARGUMENT);
        var list = await materialStore.ListForAsync(run.SessionKey, context.ChatThread.CaptureRestrictions(), token);

        var count = list.Materials.Count;
        var pageCount = Math.Max(1, (count + PAGE_SIZE - 1) / PAGE_SIZE);
        if (page > pageCount)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{PAGE_ARGUMENT}' is {page}, but the list has {pageCount} {(pageCount is 1 ? "page" : "pages")} only."));

        var materials = list.Materials.Reverse().Skip((page - 1) * PAGE_SIZE).Take(PAGE_SIZE).ToList();
        var texts = new Queue<string>(await guardService.SanitizeAsync([..materials.SelectMany(TextsOf)], context.PromptInjectionScope));
        return new()
        {
            JsonContent = new JsonObject
            {
                ["materials"] = new JsonArray([..materials.Select(material => Describe(material, texts))]),
                [PAGE_ARGUMENT] = page,
                ["has_more"] = page < pageCount,
                ["material_count"] = count,
                ["withheld_count"] = list.StricterCount,
            },

            // As in ReadMaterialTool: a summary may repeat an address which a model wrote.
            WebAddressesCountAsGiven = false,
        };
    }

    private static IEnumerable<PromptInjectionText> TextsOf(AgentMaterial material)
    {
        var source = PromptInjectionSource.FileContent($"{material.Id}{AgentMaterialStore.TEXT_EXTENSION}");
        yield return new(material.Title, source);
        yield return new(material.Summary, source);
    }

    /// <summary>
    /// Describes a material for the model.
    /// </summary>
    /// <param name="material">The material.</param>
    /// <param name="texts">The filtered texts, in the order of TextsOf.</param>
    private static JsonObject Describe(AgentMaterial material, Queue<string> texts)
    {
        var json = new JsonObject
        {
            ["material_id"] = material.Id,
            ["kind"] = material.Kind.ResultName,
            ["title"] = texts.Dequeue(),
            ["summary"] = texts.Dequeue(),
            ["page_count"] = material.PageCount,
        };

        if (material.StepId is { } stepId)
            json["step_id"] = stepId;

        return json;
    }
}