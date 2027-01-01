using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Answers which folder takes the mails the AI deletes.
/// </summary>
/// <remarks>
/// AI Studio never removes a mail for good: deleting means moving it into this folder, so that the user
/// can undo it. Each mailbox names one in its settings, or leaves it to AI Studio, which then creates a
/// folder of its own. That one is the default since many servers empty the trash on their own, and some
/// do not tell which folder their trash is.<br/><br/>
/// No index holds the mails of such a folder, cf. MailFolderSelection, or the AI would still find them.
/// </remarks>
public static class MailDeletionFolder
{
    /// <summary>
    /// The name of the folder AI Studio creates. It stays the same in every language, since users may change theirs, and may use the mailbox on several computers.
    /// </summary>
    public const string DEFAULT_NAME = "MindWork AI Studio - Deleted Mails";

    /// <summary>
    /// Finds the folder for deleted mails.
    /// </summary>
    /// <remarks>
    /// The one AI Studio created is found by its name wherever it lies, since not every server has
    /// folders next to the inbox. One which somebody threw away does not count.
    /// </remarks>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <param name="chosenFolder">The full name of the chosen folder, or empty for the one AI Studio creates.</param>
    /// <returns>The folder, or null when the server lists none.</returns>
    public static MailServerFolder? Find(IReadOnlyList<MailServerFolder> serverFolders, string chosenFolder) => string.IsNullOrEmpty(chosenFolder)
        ? serverFolders.Where(folder => HasDefaultName(folder) && !MailFolderSelection.IsDiscarded(folder, serverFolders)).MinBy(folder => folder.FullName.Length)
        : serverFolders.FirstOrDefault(folder => folder.FullName == chosenFolder);

    /// <summary>
    /// Whether the user has to choose the folder, because the one AI Studio creates would be of no use.
    /// </summary>
    /// <remarks>
    /// Some servers, Gmail among them, have a folder which shows all mails, wherever they lie. Only what
    /// lies in the trash is missing there. A mail in any other folder would still be found.
    /// </remarks>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    public static bool NeedsChoice(IReadOnlyList<MailServerFolder> serverFolders) => serverFolders.Any(folder => folder.SpecialUse is MailFolderSpecialUse.ALL);

    /// <summary>
    /// Whether the user still has to choose the folder of a mailbox, as far as its index tells. It may not know every folder of the server.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="storedFolders">The folders the index knows.</param>
    public static bool IsChoiceMissing(DataSourceMailbox mailbox, IReadOnlyList<MailFolderRecord> storedFolders) =>
        string.IsNullOrEmpty(mailbox.DeletionFolder) && storedFolders.Any(folder => folder.SpecialUse is MailFolderSpecialUse.ALL);

    /// <summary>
    /// What to call the folder of a mailbox without asking its server: the full name of the chosen one, or the name of the one AI Studio creates.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    public static string GetName(DataSourceMailbox mailbox) => string.IsNullOrEmpty(mailbox.DeletionFolder) ? DEFAULT_NAME : mailbox.DeletionFolder;

    /// <summary>
    /// Whether a folder can take the deleted mails.
    /// </summary>
    /// <remarks>
    /// Its mails leave the index together with those of its subfolders. So it is never the inbox, nor a
    /// folder to which a mailbox of the account is limited or which contains such a folder. The
    /// virtual folders only show what lies elsewhere, and the mails in the folders for sent mails, for
    /// drafts, and for junk have a meaning of their own.
    /// </remarks>
    /// <param name="folder">The folder.</param>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <param name="account">The account of the mailbox.</param>
    public static bool IsSuitable(MailServerFolder folder, IReadOnlyList<MailServerFolder> serverFolders, MailAccount account)
    {
        if (!folder.CanSelect || folder.IsInbox || folder.SpecialUse is MailFolderSpecialUse.ALL or MailFolderSpecialUse.FLAGGED or MailFolderSpecialUse.IMPORTANT or MailFolderSpecialUse.SENT or MailFolderSpecialUse.DRAFTS)
            return false;

        if (MailFolderSelection.IsWithin(folder, MailFolderSpecialUse.JUNK, serverFolders) || MailFolderSelection.ContainsAny(folder, account.RootFolders, serverFolders))
            return false;

        return !NeedsChoice(serverFolders) || MailFolderSelection.IsWithin(folder, MailFolderSpecialUse.TRASH, serverFolders);
    }

    /// <summary>
    /// Finds all folders of an account whose mails count as deleted.
    /// </summary>
    /// <remarks>
    /// The folder AI Studio created is among them even when the user chose another one later, since
    /// the mails deleted until then still lie there.
    /// </remarks>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <param name="chosenFolders">The folders chosen for deleted mails, cf. MailAccount.DeletionFolders.</param>
    /// <returns>The folders, without those inside them.</returns>
    public static IEnumerable<MailServerFolder> FindAll(IReadOnlyList<MailServerFolder> serverFolders, IReadOnlyCollection<string> chosenFolders) =>
        serverFolders.Where(folder => !folder.IsInbox && (HasDefaultName(folder) || chosenFolders.Contains(folder.FullName)));

    private static bool HasDefaultName(MailServerFolder folder) => folder.Name == DEFAULT_NAME;
}