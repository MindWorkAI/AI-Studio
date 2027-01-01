using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// The folders of a mailbox in which AI Studio may change mails.
/// </summary>
/// <remarks>
/// They lie at or below the root folder of the mailbox, and the index knows them. The folders for sent
/// mails and for drafts may be in the index although they lie outside the root folder, cf.
/// MailFolderSelection. Then AI Studio reads them, but changes nothing there. The folder for the mails
/// which the AI deleted is never among them: no index knows it, and only a deletion puts mails there.
/// </remarks>
internal sealed class ChangeableMailFolders
{
    private readonly Dictionary<string, MailFolderRecord> folders;
    private readonly HashSet<string> otherFolderPaths;

    private ChangeableMailFolders(IEnumerable<MailFolderRecord> folders, IEnumerable<string> otherFolderPaths)
    {
        this.folders = folders.ToDictionary(folder => folder.Path, StringComparer.Ordinal);
        this.otherFolderPaths = otherFolderPaths.Where(path => !this.folders.ContainsKey(path)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Picks the folders as the server lists them right now. Everything which changes mails relies on this.
    /// </summary>
    /// <param name="serverFolders">The folders of the server.</param>
    /// <param name="storedFolders">The folders of the index.</param>
    /// <param name="rootFolder">The full name of the root folder, or empty for the whole mailbox.</param>
    /// <param name="deletionFolders">The folders chosen for deleted mails, cf. MailAccount.DeletionFolders.</param>
    public static ChangeableMailFolders FromServer(IReadOnlyList<MailServerFolder> serverFolders, IReadOnlyList<MailFolderRecord> storedFolders, string rootFolder, IReadOnlyCollection<string> deletionFolders)
    {
        var paths = MailFolderSelection.Select(serverFolders, rootFolder, false, deletionFolders).Folders.Select(folder => folder.FullName).ToHashSet(StringComparer.Ordinal);
        return new(storedFolders.Where(folder => paths.Contains(folder.Path)), serverFolders.Select(folder => folder.FullName));
    }

    /// <summary>
    /// Picks the folders by the index alone, to tell the user beforehand what a change would do.
    /// </summary>
    /// <param name="storedFolders">The folders of the index.</param>
    /// <param name="rootFolder">The full name of the root folder, or empty for the whole mailbox.</param>
    public static ChangeableMailFolders FromIndex(IReadOnlyList<MailFolderRecord> storedFolders, string rootFolder) =>
        new(storedFolders.Where(folder => MailFolderSelection.IsWithinRoot(folder.Path, folder.SpecialUse, rootFolder)), storedFolders.Select(folder => folder.Path));

    /// <summary>
    /// Finds what the index knows about one of the folders.
    /// </summary>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <returns>The folder, or null when AI Studio may change nothing there.</returns>
    public MailFolderRecord? Find(string folderPath) => this.folders.GetValueOrDefault(folderPath);

    /// <summary>
    /// Whether a folder exists in which AI Studio may change nothing.
    /// </summary>
    /// <param name="folderPath">The full path of the folder.</param>
    public bool IsOffLimits(string folderPath) => this.otherFolderPaths.Contains(folderPath);

    /// <summary>
    /// Whether a mail can be sorted into a folder.
    /// </summary>
    /// <remarks>
    /// The virtual folders only show what lies elsewhere. The trash, the junk folder, and the folders inside them are
    /// never among the folders at all, once the server was asked.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    public bool TakesMails(string folderPath) => this.Find(folderPath) is { } folder && !IsVirtual(folder);

    /// <summary>
    /// Whether a folder shows mails which usually lie in another one as well.
    /// </summary>
    /// <param name="folder">The folder.</param>
    public static bool IsVirtual(MailFolderRecord folder) => folder.SpecialUse is MailFolderSpecialUse.ALL or MailFolderSpecialUse.FLAGGED or MailFolderSpecialUse.IMPORTANT;
}