using System.Text.Json.Nodes;

using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Tells the model what came of a call of Create Mail Folder or Rename Mail Folder.
/// </summary>
/// <remarks>
/// The only paths in there are made of what the model wrote itself and of the root folder from the settings of the mailbox.
/// So there is nothing to filter for prompt injections.
/// </remarks>
internal static class MailFolderResults
{
    /// <summary>
    /// Describes the result of a call.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="folderPath">The full path of the folder before it got its new name, or of the one around the new folder, empty for the top level of the mailbox.</param>
    /// <param name="outcome">What came of it: the folder is there, or nobody knows.</param>
    public static JsonObject Describe(MailFolderCall call, string folderPath, MailFolderOutcome outcome)
    {
        var isDone = outcome.Status is MailboxChangeStatus.DONE;
        var description = new JsonObject
        {
            ["mailbox"] = new JsonObject { ["id"] = call.Mailbox.Id, ["name"] = call.Mailbox.Name },
            [call.IsRenaming ? RenameMailFolderTool.NEW_NAME_ARGUMENT : CreateMailFolderTool.NAME_ARGUMENT] = call.Name,
            ["result"] = isDone ? call.IsRenaming ? "renamed" : "created" : "unclear",
        };

        if (folderPath.Length > 0)
            description[call.IsRenaming ? "old_folder" : CreateMailFolderTool.PARENT_FOLDER_ARGUMENT] = folderPath;

        if (outcome.FolderPath is not null)
            description[MailToolArguments.FOLDER_ARGUMENT] = outcome.FolderPath;

        var issues = new JsonArray();
        if (!isDone)
            issues.Add($"The connection to the mail server broke, so nobody knows whether the folder {(call.IsRenaming ? "got its new name" : "exists now")}. Do not repeat the call. Look for the folder with {ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID} after the next sync, and tell the user.");
        else if (outcome.IsIndexBehind)
            issues.Add(call.IsRenaming ? "The index of AI Studio still knows the folder by its old name, so your other tools find nothing there before the next sync." : "The index of AI Studio does not know the folder yet, so your other tools cannot use it before the next sync.");

        if (outcome.LostEarlierChanges)
            issues.Add("The user can no longer undo what you changed in this folder before, such as mails you moved there. Tell the user.");

        // With an index which is up to date, a sync is nothing the model has to wait for:
        if (outcome.IsIndexBehind)
        {
            description["sync_requested"] = outcome.IsSyncRequested;
            if (!outcome.IsSyncRequested)
                issues.Add("No sync could be started, e.g., because the user paused the updates of this mailbox.");
        }

        if (issues.Count > 0)
            description["issues"] = issues;

        return description;
    }
}