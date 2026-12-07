using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows below an answer what the user decided about the tool calls which needed their confirmation, one notice
/// per tool, see ToolApprovalNoticeBuilder.
/// </summary>
public partial class ToolApprovalNotices : ComponentBase
{
    /// <summary>
    /// The tool calls of the answer.
    /// </summary>
    [Parameter]
    public IReadOnlyList<ToolInvocationTrace> Invocations { get; set; } = [];
}