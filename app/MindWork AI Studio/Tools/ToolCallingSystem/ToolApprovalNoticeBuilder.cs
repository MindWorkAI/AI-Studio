using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Tells below an answer what the user decided about the tool calls which needed their confirmation.
/// </summary>
/// <remarks>
/// Read from the traces, which are stored with the answer, so the notice stays when the answer is written
/// and after the chat was loaded again. Without it, only the reasoning of the model would tell why an
/// answer lacks what a declined call would have found.<br/><br/>
/// One notice per tool rather than one per call: a model which searches five times would otherwise stack
/// five notices saying the same. Blue when every call ran, red when none did, and orange when the user
/// allowed some and declined others. The component ToolApprovalNotices shows them.
/// </remarks>
public static class ToolApprovalNoticeBuilder
{
    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolApprovalNoticeBuilder).Namespace, nameof(ToolApprovalNoticeBuilder));

    /// <summary>
    /// Builds one notice per tool whose calls needed the confirmation of the user.
    /// </summary>
    /// <param name="invocations">The tool calls of an answer.</param>
    /// <returns>The notices, in the order the tools were first called; empty when no call needed a confirmation.</returns>
    public static IReadOnlyList<ToolApprovalNotice> Build(IEnumerable<ToolInvocationTrace> invocations) => invocations
        .Where(invocation => invocation.Approval is not ToolApprovalDecision.NONE || invocation.Status is ToolInvocationTraceStatus.DECLINED)
        .OrderBy(invocation => invocation.Order)
        .GroupBy(invocation => invocation.ToolName, StringComparer.Ordinal)
        .Select(calls => Notice(calls.Key, calls.ToList()))
        .ToList();

    private static ToolApprovalNotice Notice(string toolName, IReadOnlyList<ToolInvocationTrace> calls)
    {
        var declined = calls.Where(call => call.Status is ToolInvocationTraceStatus.DECLINED).ToList();
        var ran = calls.Count - declined.Count;

        if (declined.Count is 0)
            return calls.Any(call => call.Approval is ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT)
                ? new(Severity.Info, string.Format(TA("You allowed the tool '{0}' for this chat."), toolName))
                : new(Severity.Info, string.Format(TA("You allowed the tool '{0}' to run."), toolName));

        if (ran is 0)
            return declined.All(call => call.Approval is ToolApprovalDecision.NONE)
                ? new(Severity.Error, string.Format(TA("The tool '{0}' needs your confirmation, which cannot be given here, so it did not run. The answer may therefore be outdated or incomplete."), toolName))
                : new(Severity.Error, string.Format(TA("You declined the tool '{0}', so it did not run. The answer may therefore be outdated or incomplete."), toolName));

        return new(Severity.Warning, string.Format(TA("You allowed the tool '{0}' for some of its calls and declined the others. The answer may therefore be incomplete."), toolName));
    }
}