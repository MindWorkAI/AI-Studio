using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Says what a call of Create Mail Folder or Rename Mail Folder is about to do, for the user who confirms it.
/// </summary>
/// <remarks>
/// Unlike with the tools which change mails, AI Studio has no undo for either of them, so the confirmation says so.
/// </remarks>
internal static class MailFolderSentences
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailFolderSentences).Namespace, nameof(MailFolderSentences));

    /// <summary>
    /// Describes a call.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="folderPath">The full path of the folder to rename, or of the one in which to create another one, empty for the top level of the mailbox.</param>
    /// <param name="mayAllowForChat">Whether the user may allow the tool for the rest of the chat.</param>
    public static IReadOnlyList<ToolCallSentence> Describe(MailFolderCall call, string folderPath, bool mayAllowForChat)
    {
        var mailbox = MailCallSentences.Mailboxes([call.Mailbox]);
        if (call.IsRenaming)
            return
            [
                new(TB("The AI wants to rename the folder '{0}' of the mailbox '{1}'."), [ToolCallValue.OfPath(folderPath), mailbox]),
                new(TB("The new name of the folder is '{0}'."), [ToolCallValue.Of(call.Name)]),
                new(TB("The mails and the folders inside it stay there.")),

                // Most servers keep such rules by the name of the folder, and nothing tells AI Studio about them:
                new(TB("Rules of the mail server which sort mails into this folder may fail afterward, because they look for its old name.")),
                new(TB("There is no undo for this in AI Studio. The folder gets its old name back only when somebody renames it once more.")),
            ];

        List<ToolCallSentence> sentences =
        [
            new(TB("The AI wants to create the folder '{0}' in the mailbox '{1}'."), [ToolCallValue.Of(call.Name), mailbox]),
            folderPath.Length > 0 ? new(TB("The new folder goes into the folder '{0}'."), [ToolCallValue.OfPath(folderPath)]) : new(TB("The new folder goes to the top level of the mailbox.")),
            new(TB("There is no undo for this in AI Studio, but the folder can be deleted in a mail program.")),
        ];

        if (mayAllowForChat)
            sentences.Add(new(TB("Allowing this for the whole chat covers every further folder which the AI creates.")));

        return sentences;
    }
}