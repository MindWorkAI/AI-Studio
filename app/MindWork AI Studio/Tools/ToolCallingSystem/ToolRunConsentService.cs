using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Asks once, before an assistant works in the background, whether its tools which need confirmation may run.
/// </summary>
/// <remarks>
/// A request which nobody sees, such as one document of a batch, the research of the SWOT analysis, or a hidden
/// answer of an assistant, cannot show a single tool call for confirmation, see ChatThread.RuntimeAsksForToolApproval.
/// Such work often calls its tools many times, e.g., one web search after another, so a confirmation for every call
/// would not scale either. The user therefore decides once, before the work starts, without seeing a single call;
/// ToolRunConsentDialog says so.<br/><br/>
/// What to ask about follows ToolRunConsentPlan: nothing, while the settings let the tools run without asking. Where
/// an allowance given beforehand does not count, because the organization forbids it or a tool asks before every
/// call, the user learns that the work runs without these tools, or that it cannot start.<br/><br/>
/// The caller puts the allowed collections into ChatThread.RuntimeApprovedToolCollectionIds of every thread of the
/// work, and decides how long the consent holds, e.g., for one run or for one thread.
/// </remarks>
public sealed class ToolRunConsentService(ToolRegistry toolRegistry, SettingsManager settingsManager, MessageBus messageBus)
{
    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolRunConsentService).Namespace, nameof(ToolRunConsentService));

    /// <summary>
    /// Asks the user, where needed, whether these tools may run without asking during work in the background.
    /// </summary>
    /// <param name="dialogService">The dialog service of the caller.</param>
    /// <param name="runnableToolIds">The tools or collections the work may use.</param>
    /// <param name="options">How to ask, e.g., whether the work makes sense without the tools.</param>
    /// <param name="alreadyDecided">The collections decided before, which are not asked about again.</param>
    /// <returns>What the user decided, with the collections they allowed.</returns>
    public async Task<ToolRunConsent> AskAsync(IDialogService dialogService, IEnumerable<string> runnableToolIds, ToolRunConsentOptions options, IReadOnlySet<string>? alreadyDecided = null)
    {
        var policy = ToolApprovalPolicy.From(settingsManager, toolRegistry);
        var definitionsByToolId = new Dictionary<string, ToolDefinition>(StringComparer.Ordinal);
        var implementationsByToolId = new Dictionary<string, IToolImplementation>(StringComparer.Ordinal);
        foreach (var toolId in toolRegistry.ExpandSelection(runnableToolIds))
        {
            if (toolRegistry.GetDefinition(toolId) is not { } definition || toolRegistry.GetImplementation(definition.ImplementationKey) is not { } implementation)
                continue;

            definitionsByToolId[toolId] = definition;
            implementationsByToolId[toolId] = implementation;
        }

        var plan = ToolRunConsentPlan.Of(policy, implementationsByToolId, alreadyDecided);
        if (plan.CollectionsWhichCannotRun.Count > 0)
        {
            var toolNames = string.Join(", ", (await GetCatalogAsync(plan.CollectionsWhichCannotRun)).Select(tool => tool.DisplayName));
            // Where the organization forbids allowances beforehand, every collection ends up here; otherwise only tools which ask before every call:
            var message = policy.MayApproveForWholeChat switch
            {
                false when options.MayRunWithoutTools => TA("Your organization requires you to confirm every call of these tools: {0}. This assistant cannot show individual calls for confirmation, so it runs without these tools."),
                false => TA("Your organization requires you to confirm every call of these tools: {0}. This assistant cannot show individual calls for confirmation, so it cannot start."),
                true when options.MayRunWithoutTools => TA("These tools ask you to confirm every individual call: {0}. This assistant cannot show individual calls for confirmation, so it runs without these tools."),
                true => TA("These tools ask you to confirm every individual call: {0}. This assistant cannot show individual calls for confirmation, so it cannot start."),
            };

            await messageBus.SendWarning(new(AppIcons.TOOL_CALL_AWAITS_CONFIRMATION, string.Format(message, toolNames)));
            if (!options.MayRunWithoutTools)
                return ToolRunConsent.CANCELED;
        }

        if (plan.CollectionsToAsk.Count is 0)
            return plan.CollectionsWhichCannotRun.Count is 0 ? ToolRunConsent.NOT_NEEDED : ToolRunConsent.WITHOUT_TOOLS;

        // Only what the dialog shows may run, so a collection without an entry stays unallowed:
        var tools = await GetCatalogAsync(plan.CollectionsToAsk);
        return await ToolRunConsentDialog.ShowAsync(dialogService, tools, options) switch
        {
            ToolRunConsentOutcome.ALLOWED => new(ToolRunConsentOutcome.ALLOWED, tools.Select(tool => tool.Id).ToHashSet(StringComparer.Ordinal)),
            ToolRunConsentOutcome.CANCELED => ToolRunConsent.CANCELED,
            _ => ToolRunConsent.WITHOUT_TOOLS,
        };

        Task<IReadOnlyList<ToolCatalogItem>> GetCatalogAsync(IReadOnlySet<string> collectionIds) => toolRegistry.GetCatalogAsync(definitionsByToolId
            .Where(entry => collectionIds.Contains(policy.GetCollectionId(entry.Key)))
            .Select(entry => entry.Value));
    }
}