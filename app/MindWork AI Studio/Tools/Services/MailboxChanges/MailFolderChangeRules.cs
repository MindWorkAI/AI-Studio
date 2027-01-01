using System.Text;

using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Answers where AI Studio may create a folder, and which folders it may rename.
/// </summary>
/// <remarks>
/// Everything stays at or below the root folder of the mailbox, and out of the trash, the junk folder, and the folders
/// for deleted mails, cf. MailFolderSelection. A folder whose name somebody relies on keeps it: the server the ones it
/// marks, the settings of every mailbox of the account the ones they name.
/// </remarks>
internal static class MailFolderChangeRules
{
    /// <summary>
    /// Finds out what speaks against creating a folder.
    /// </summary>
    /// <param name="parentFolderPath">The full path of the folder to create it in, or empty for the top level of the mailbox.</param>
    /// <param name="topLevelFolderPath">Where the server keeps the folders of the top level, cf. ImapMailboxConnector.TopLevelFolderPath.</param>
    /// <param name="name">The name of the new folder.</param>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <param name="rootFolder">The full name of the root folder, or empty for the whole mailbox.</param>
    /// <param name="account">The account of the mailbox.</param>
    /// <returns>The obstacle, or null when there is none.</returns>
    public static MailboxChangeStatus? FindCreationObstacle(string parentFolderPath, string topLevelFolderPath, string name, IReadOnlyList<MailServerFolder> serverFolders, string rootFolder, MailAccount account)
    {
        if (string.IsNullOrEmpty(parentFolderPath))
            return string.IsNullOrEmpty(rootFolder) ? FindNameObstacle(topLevelFolderPath, name, null, serverFolders, account) : MailboxChangeStatus.FOLDER_NOT_AVAILABLE;

        // On a server without a hierarchy, no folder lies inside another one:
        return FindChangeable(parentFolderPath, serverFolders, rootFolder, account) is { DirectorySeparator: not '\0', SpecialUse: not (MailFolderSpecialUse.ALL or MailFolderSpecialUse.FLAGGED or MailFolderSpecialUse.IMPORTANT) } parentFolder
            ? FindNameObstacle(parentFolder.FullName, name, null, serverFolders, account)
            : MailboxChangeStatus.FOLDER_NOT_AVAILABLE;
    }

    /// <summary>
    /// Finds out what speaks against giving a folder another name.
    /// </summary>
    /// <remarks>
    /// The folders inside it get another path as well, so none of them may be one which has to keep its name.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="newName">The new name, without the path.</param>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <param name="rootFolder">The full name of the root folder, or empty for the whole mailbox.</param>
    /// <param name="account">The account of the mailbox.</param>
    /// <returns>The obstacle, or null when there is none.</returns>
    public static MailboxChangeStatus? FindRenamingObstacle(string folderPath, string newName, IReadOnlyList<MailServerFolder> serverFolders, string rootFolder, MailAccount account)
    {
        if (FindChangeable(folderPath, serverFolders, rootFolder, account) is not { } folder)
            return MailboxChangeStatus.FOLDER_NOT_AVAILABLE;

        var namesInSettings = account.RootFolders.Concat(MailDeletionFolder.FindAll(serverFolders, account.DeletionFolders).Select(deletionFolder => deletionFolder.FullName)).ToList();
        if (MailFolderSelection.ContainsAny(folder, namesInSettings, serverFolders) || serverFolders.Any(otherFolder => (otherFolder.IsInbox || otherFolder.SpecialUse is not MailFolderSpecialUse.NONE) && MailFolderSelection.IsWithin(otherFolder, [folder])))
            return MailboxChangeStatus.FOLDER_KEEPS_NAME;

        return FindNameObstacle(folder.ParentFullName, newName, folder, serverFolders, account);
    }

    /// <summary>
    /// Finds the folder which got a name just now.
    /// </summary>
    /// <remarks>
    /// A server may store a name in another form than it was sent, e.g., an umlaut as a single character. So a folder whose
    /// name only looks the same counts when none has exactly this name.
    /// </remarks>
    /// <param name="parentFolderPath">The full path of the folder it lies in, or empty.</param>
    /// <param name="name">The name.</param>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <returns>The folder, or null when there is none.</returns>
    public static MailServerFolder? FindNamed(string parentFolderPath, string name, IReadOnlyList<MailServerFolder> serverFolders)
    {
        var neighbors = serverFolders.Where(folder => folder.ParentFullName == parentFolderPath).ToList();
        return neighbors.FirstOrDefault(folder => folder.Name == name) ?? neighbors.FirstOrDefault(folder => IsSameName(folder.Name, name));
    }

    /// <summary>
    /// Finds a folder in which, or to which, AI Studio may do something.
    /// </summary>
    /// <remarks>
    /// One which only groups others counts as well, although it holds no mails and is thus in no index. The case
    /// matters for every name but that of the inbox.
    /// </remarks>
    private static MailServerFolder? FindChangeable(string folderPath, IReadOnlyList<MailServerFolder> serverFolders, string rootFolder, MailAccount account) =>
        MailFolderSelection.Select(serverFolders.Select(folder => folder with { CanSelect = true }).ToList(), rootFolder, false, account.DeletionFolders).Folders
            .FirstOrDefault(folder => folder.FullName.Equals(folderPath, folder.IsInbox ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));

    /// <summary>
    /// Finds out what speaks against a name.
    /// </summary>
    /// <remarks>
    /// A name which differs from another one in the case alone is taken as well. Some servers take both for the same, and
    /// nobody wants two such folders next to each other.<br/><br/>
    /// A folder which gets a name from the settings of a mailbox would change its meaning without anybody noticing, e.g.,
    /// its mails would count as deleted and leave the index.
    /// </remarks>
    /// <param name="parentFolderPath">The full path of the folder it lies in, or empty.</param>
    /// <param name="name">The name.</param>
    /// <param name="renamedFolder">The folder which gets the name, or null for a new one.</param>
    /// <param name="serverFolders">The folders as the server lists them.</param>
    /// <param name="account">The account of the mailbox.</param>
    private static MailboxChangeStatus? FindNameObstacle(string parentFolderPath, string name, MailServerFolder? renamedFolder, IReadOnlyList<MailServerFolder> serverFolders, MailAccount account)
    {
        var separator = (serverFolders.FirstOrDefault(folder => folder.FullName == parentFolderPath) ?? serverFolders.FirstOrDefault())?.DirectorySeparator ?? '\0';
        if (!ImapMailboxConnector.IsValidFolderName(name, separator))
            return MailboxChangeStatus.FOLDER_NAME_INVALID;

        if (IsSameName(name, MailDeletionFolder.DEFAULT_NAME))
            return MailboxChangeStatus.FOLDER_NAME_RESERVED;

        if (name == renamedFolder?.Name || serverFolders.Any(folder => folder.FullName != renamedFolder?.FullName && folder.ParentFullName == parentFolderPath && IsSameName(folder.Name, name)))
            return MailboxChangeStatus.FOLDER_NAME_TAKEN;

        var path = string.IsNullOrEmpty(parentFolderPath) ? name : $"{parentFolderPath}{separator}{name}";
        return account.RootFolders.Concat(account.DeletionFolders).Any(namedPath => namedPath == path || namedPath.StartsWith($"{path}{separator}", StringComparison.Ordinal))
            ? MailboxChangeStatus.FOLDER_NAME_RESERVED
            : null;
    }

    /// <summary>
    /// Whether two names, or two paths, look the same to a reader but for the case.
    /// </summary>
    /// <param name="name">The one name.</param>
    /// <param name="otherName">The other name.</param>
    public static bool IsSameName(string name, string otherName) => Compose(name).Equals(Compose(otherName), StringComparison.OrdinalIgnoreCase);

    private static string Compose(string name)
    {
        try
        {
            return name.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            // The name holds half a character, which a server may have cut off. It has no other form:
            return name;
        }
    }
}