using System.Text.Json.Nodes;

using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Tells the model what came of a call of Mark Mails, Move Mails, or Delete Mails.
/// </summary>
/// <remarks>
/// Only AI Studio's own values: ids, counts, points in time, and sentences of its own, besides what the model wrote
/// itself, the names the user gave the mailboxes, and the folder the user chose for deleted mails. So there is nothing
/// to filter for prompt injections.
/// </remarks>
internal static class MailChangeResults
{
    /// <summary>
    /// Describes the result of a call.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="prepared">Which mails were to change.</param>
    /// <param name="outcomes">What came of it, by the id of the mailbox. One is missing when nothing was sent to its server.</param>
    /// <param name="timeZone">The time zone of the user.</param>
    public static JsonObject Describe(MailChangeCall call, PreparedMailChange prepared, IReadOnlyDictionary<string, MailboxChangeOutcome> outcomes, TimeZoneInfo timeZone)
    {
        var description = new JsonObject();
        if (call.SetRead is { } setRead)
            description[MarkMailsTool.SET_READ_ARGUMENT] = setRead;

        if (call.SetFlagged is { } setFlagged)
            description[MarkMailsTool.SET_FLAGGED_ARGUMENT] = setFlagged;

        if (call.TargetFolder is { } targetFolder)
            description[MoveMailsTool.TARGET_FOLDER_ARGUMENT] = targetFolder;

        if (call.MailIds is null)
            description["conditions"] = MailToolResults.DescribeConditions(call.Conditions, timeZone);

        description["mailboxes"] = new JsonArray([..prepared.Mailboxes.Select(change => DescribeMailbox(call, change, outcomes.GetValueOrDefault(change.Mailbox.Id), timeZone))]);
        if (prepared.UnknownMailIds.Count > 0)
            description["unknown_mail_ids"] = new JsonArray([..prepared.UnknownMailIds.Select(mailId => (JsonNode?)mailId)]);

        if (prepared.UnconfirmedCount > 0)
            description["unconfirmed_mail_count"] = prepared.UnconfirmedCount;

        return description;
    }

    private static JsonObject DescribeMailbox(MailChangeCall call, PreparedMailboxChange change, MailboxChangeOutcome? outcome, TimeZoneInfo timeZone)
    {
        var results = new Dictionary<string, MailChangeResult>(change.Preview.Unchanged, StringComparer.Ordinal);
        foreach (var mailId in change.Request.MailIds)
            results[mailId] = outcome?.Results.GetValueOrDefault(mailId) ?? MailChangeResult.NOT_REACHED;

        var description = new JsonObject
        {
            ["id"] = change.Mailbox.Id,
            ["name"] = change.Mailbox.Name,
            ["changed_mail_count"] = results.Values.Count(result => result is MailChangeResult.CHANGED),
        };

        if (call.IsDeletion)
            description["deletion_folder"] = MailDeletionFolder.GetName(change.Mailbox);

        var unchanged = results.Values.Where(result => result is not MailChangeResult.CHANGED).CountBy(result => result).OrderBy(group => group.Key).ToList();
        if (unchanged.Count > 0)
            description["unchanged_mails"] = new JsonArray([..unchanged.Select(group => new JsonObject { ["result"] = GetName(group.Key), ["mail_count"] = group.Value, ["meaning"] = Explain(group.Key) })]);

        if (call.MailIds is not null)
            description["mails"] = new JsonArray([..results.Select(mail => new JsonObject { ["mail_id"] = mail.Key, ["result"] = GetName(mail.Value) })]);

        var issues = new JsonArray();
        if (change.FolderIsMissing)
            issues.Add("This mailbox has no folder as the conditions name it, so none of its mails was picked.");

        if (outcome is null && change.Request.MailIds.Count > 0)
            issues.Add("The user stopped the call before it was the turn of this mailbox.");

        if (outcome is not null && DescribeEarlyEnd(outcome.Status) is { } earlyEnd)
            issues.Add(earlyEnd);

        // Conditions pick only mails which are in the index, so the model has to know what is not in there:
        if (call.MailIds is null)
            MailToolResults.DescribeCoverage(description, issues, change.Coverage, timeZone);

        if (outcome is { ElsewhereCount: > 0 })
            issues.Add($"{outcome.ElsewhereCount} of the {(call.IsDeletion ? "deleted" : "moved")} mails also lie in another folder of the user, where they stay.");

        if (outcome is { LeftIndexCount: > 0 })
            issues.Add($"{outcome.LeftIndexCount} of the changed mails are older than the period AI Studio indexes, so none of your tools finds them any more. The user can still undo the change.");

        if (outcome is { IsSyncRequested: true })
        {
            description["sync_requested"] = true;
            issues.Add("The mail server turned out not to stand as the index says. AI Studio started a sync, so search again later before you change the remaining mails.");
        }

        if (issues.Count > 0)
            description["issues"] = issues;

        return description;
    }

    private static string GetName(MailChangeResult result) => result.ToString().ToLowerInvariant();

    private static string Explain(MailChangeResult result) => result switch
    {
        MailChangeResult.ALREADY_DONE => "They were already as requested.",
        MailChangeResult.OUTSIDE_ROOT => "They lie outside the folder in which AI Studio may change mails of this mailbox.",
        MailChangeResult.NOT_FOUND => "They no longer lie where the index knew them, so somebody moved or deleted them.",
        MailChangeResult.FOLDER_MISSING => "Their folder, or the one they were to go into, no longer exists on the mail server.",
        MailChangeResult.INDEX_OUTDATED => "The mail server numbered their folder anew, so nobody can tell them apart before the next sync.",
        MailChangeResult.FOLDER_READ_ONLY => "The mail server lets nobody change this in their folder.",
        MailChangeResult.REFUSED => "The mail server was asked to change them, but left them as they were.",
        MailChangeResult.COPIED_ONLY => "The mail server copied them into the other folder, but left them in their old one as well.",
        MailChangeResult.UNCERTAIN => "The connection broke while the mail server was changing them, so nobody knows what became of them.",
        _ => "The call ended before it was their turn.",
    };

    private static string? DescribeEarlyEnd(MailboxChangeStatus status) => status switch
    {
        MailboxChangeStatus.DONE => null,
        MailboxChangeStatus.STOPPED => "The user stopped the call.",
        MailboxChangeStatus.BUSY => "The mailbox was in use for too long, e.g., for a sync or a backup.",
        MailboxChangeStatus.NOT_UNDOABLE => "AI Studio could not note the change, so the user would not have been able to undo it.",
        MailboxChangeStatus.SERVER_NOT_ALLOWED => "The organization does not allow the mail server of this mailbox.",
        MailboxChangeStatus.SIGN_IN_REFUSED => "The mail server rejected the username or the password.",
        MailboxChangeStatus.PASSWORD_UNREADABLE => "The password of the mailbox could not be read from the operating system.",
        MailboxChangeStatus.CONNECTION_FAILED => "The connection to the mail server failed.",
        MailboxChangeStatus.MOVING_NOT_SUPPORTED => "The mail server cannot move single mails safely.",
        MailboxChangeStatus.TARGET_NOT_AVAILABLE => "Mails cannot be moved into the target folder, e.g., because it no longer exists on the mail server.",
        MailboxChangeStatus.DELETION_FOLDER_NOT_CHOSEN => "The settings of the mailbox do not name the folder for deleted mails yet, which has to be the trash in this mailbox.",
        MailboxChangeStatus.DELETION_FOLDER_MISSING => "The folder for deleted mails no longer exists on the mail server.",
        MailboxChangeStatus.DELETION_FOLDER_UNSUITABLE => "The folder which the settings of the mailbox name for deleted mails cannot take them.",
        MailboxChangeStatus.SERVER_REFUSED => "The mail server reported an error, e.g., because the mailbox is full.",
        _ => "The mailbox or its index cannot be reached right now.",
    };
}