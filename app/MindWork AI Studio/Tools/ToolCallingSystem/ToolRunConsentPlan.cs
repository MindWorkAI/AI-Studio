namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Which tool collections a run whose tool calls nobody sees asks the user about, and which cannot run there at all.
/// </summary>
/// <param name="CollectionsToAsk">The collections whose calls may need confirmation, and which the user may allow beforehand.</param>
/// <param name="CollectionsWhichCannotRun">The collections whose calls may need confirmation, which no allowance given beforehand lets run.</param>
public sealed record ToolRunConsentPlan(IReadOnlySet<string> CollectionsToAsk, IReadOnlySet<string> CollectionsWhichCannotRun)
{
    /// <summary>
    /// Decides what to ask about before a run, from what the settings and the tools say.
    /// </summary>
    /// <remarks>
    /// A collection is asked about when one of its tools may need confirmation in the current mode, see
    /// ToolApprovalRules.MayRequireApproval. Whether an allowance given beforehand counts follows the same rule as an
    /// allowance for the chat, see ToolApprovalRules.MayApproveForWholeChat: where the organization forbids it, or for a
    /// tool which asks for every call, the collection cannot run in such a run. A collection with tools of both kinds
    /// appears in both sets, since the allowance counts only for some of its tools.
    /// </remarks>
    /// <param name="policy">What the settings say about confirming tool calls.</param>
    /// <param name="implementationsByToolId">The tools the run may use, by their IDs.</param>
    /// <param name="alreadyDecided">The collections decided before, which are neither asked about nor reported again.</param>
    /// <returns>What to ask about, and what cannot run.</returns>
    public static ToolRunConsentPlan Of(ToolApprovalPolicy policy, IReadOnlyDictionary<string, IToolImplementation> implementationsByToolId, IReadOnlySet<string>? alreadyDecided = null)
    {
        var toAsk = new HashSet<string>(StringComparer.Ordinal);
        var cannotRun = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (toolId, implementation) in implementationsByToolId)
        {
            if (!ToolApprovalRules.MayRequireApproval(policy, toolId, implementation))
                continue;

            var collectionId = policy.GetCollectionId(toolId);
            if (alreadyDecided is not null && alreadyDecided.Contains(collectionId))
                continue;

            if (ToolApprovalRules.MayApproveForWholeChat(policy, implementation))
                toAsk.Add(collectionId);
            else
                cannotRun.Add(collectionId);
        }

        return new(toAsk, cannotRun);
    }
}