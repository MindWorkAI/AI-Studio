namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the user decided about the calls of one tool which needed their confirmation, as an answer shows it,
/// see ToolApprovalNoticeBuilder.
/// </summary>
/// <param name="Severity">Info when every call ran, Error when none did, and Warning when some did.</param>
/// <param name="Message">The localized sentence the answer shows.</param>
public readonly record struct ToolApprovalNotice(Severity Severity, string Message);