using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem;

public sealed class ToolInvocationTrace
{
    public int Order { get; set; }

    public string ToolId { get; set; } = string.Empty;

    public string ToolName { get; set; } = string.Empty;

    public string ToolIcon { get; set; } = AppIcons.TOOL;

    public string ToolCallId { get; set; } = string.Empty;

    public ToolInvocationTraceStatus Status { get; set; } = ToolInvocationTraceStatus.NONE;

    public bool WasExecuted { get; set; }

    public string StatusMessage { get; set; } = string.Empty;

    /// <summary>
    /// What the user decided about this call, see ToolApprovalRules.
    /// </summary>
    /// <remarks>
    /// Stored with the answer, so the answer keeps saying what the user allowed or declined.
    /// RUN_ALWAYS_IN_THIS_CHAT also for a call which ran without asking, because the user allowed
    /// its tool for the chat before. NONE for a call which needed no confirmation, and for a
    /// DECLINED call nobody could confirm.
    /// </remarks>
    public ToolApprovalDecision Approval { get; set; } = ToolApprovalDecision.NONE;

    public Dictionary<string, string> Arguments { get; set; } = [];

    /// <summary>
    /// The arguments as the model passed them, as one JSON object, but without the values of the
    /// arguments the tool marked as sensitive, and with the length instead of the content of a file.
    /// </summary>
    /// <remarks>
    /// Arguments holds the values as text for the user to read, which loses their JSON type: a
    /// boolean reads "True", and a query "2026" reads like a number. The note which tells the model
    /// in a later message how it called the tool needs the values as the model passed them, see
    /// ToolCallHistoryNote. A name which Arguments holds but this object does not was sensitive. A
    /// trace from before this property existed holds an empty text, so all of its arguments count
    /// as such: the note then hides their values instead of guessing their types.
    /// </remarks>
    public string ArgumentsJson { get; set; } = string.Empty;

    /// <summary>
    /// The files the call wrote onto the computer of the user, see ToolExecutionResult.WrittenFiles.
    /// </summary>
    /// <remarks>
    /// Unlike the result, they are stored with the answer: they stay on the computer, so the user has to find them
    /// later on, and a tool has to know which files the AI wrote in this chat.
    /// </remarks>
    public List<WrittenFile> WrittenFiles { get; set; } = [];

    /// <summary>
    /// The changes which the call made in mailboxes, see ToolExecutionResult.MailboxChangeIds.
    /// </summary>
    /// <remarks>
    /// Stored with the answer, which lists them below itself. The journal knows for which chat a change was made, so the
    /// copy of a chat, which has the same ids, lists none.
    /// </remarks>
    public List<Guid> MailboxChangeIds { get; set; } = [];

    /// <summary>
    /// How many formulas of a table AI Studio computed for the call, see ToolExecutionResult.ComputedFormulas.
    /// </summary>
    /// <remarks>
    /// Stored with the answer, so the user can still see later on that the numbers of a table come from AI Studio and
    /// not from the AI. No call of a Mathematics tool says so, since a tool which creates a table needs none for that.
    /// </remarks>
    public int ComputedFormulas { get; set; }

    [JsonIgnore]
    public string Result { get; set; } = string.Empty;

    [JsonIgnore]
    public JsonNode? JsonResult { get; set; }

    /// <summary>
    /// The arguments this trace kept with their values, see ArgumentsJson.
    /// </summary>
    /// <remarks>
    /// AI Studio writes them itself, see ToolExecutor. Text which is no JSON object, as in a chat file
    /// changed by hand, counts as nothing kept, so the values of all arguments stay unknown.
    /// </remarks>
    /// <returns>The arguments as one JSON object, which the caller disposes, or null when none were kept.</returns>
    public JsonDocument? ReadKeptArguments()
    {
        if (string.IsNullOrWhiteSpace(this.ArgumentsJson))
            return null;

        try
        {
            var document = JsonDocument.Parse(this.ArgumentsJson);
            if (document.RootElement.ValueKind is JsonValueKind.Object)
                return document;

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The texts among the kept arguments, also those inside an array or an object.
    /// </summary>
    /// <returns>The texts, which leave out the values of sensitive arguments.</returns>
    public List<string> FindKeptTexts()
    {
        var texts = new List<string>();
        using var keptArguments = this.ReadKeptArguments();
        if (keptArguments is not null)
            JsonStringValues.Collect(keptArguments.RootElement, texts);

        return texts;
    }
}