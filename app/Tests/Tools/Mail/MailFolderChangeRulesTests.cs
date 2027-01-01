using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks where AI Studio creates folders, and which folders keep their names.
/// </summary>
[TestFixture]
public sealed class MailFolderChangeRulesTests
{
    private const string OWN_DELETED_MAILS = MailDeletionFolder.DEFAULT_NAME;

    private static readonly IReadOnlyList<MailServerFolder> SERVER_FOLDERS =
    [
        Folder("INBOX", isInbox: true),
        Folder("INBOX/Rechnungen"),
        Folder("Ablage"),
        Folder("Ablage/Gelöscht"),
        Folder("Ablage/Gelöscht/Alt"),
        Folder("Ablage/Offen"),
        Folder("Alle", MailFolderSpecialUse.ALL),
        Folder("Archiv", MailFolderSpecialUse.ARCHIVE),
        Folder("Archiv/2025"),
        Folder("Entwürfe", MailFolderSpecialUse.DRAFTS),
        Folder("Gesendet", MailFolderSpecialUse.SENT),
        Folder("Gruppe", canSelect: false),
        Folder("Gruppe/Intern"),
        Folder("Markiert", MailFolderSpecialUse.FLAGGED),
        Folder(OWN_DELETED_MAILS),
        Folder("Papierkorb", MailFolderSpecialUse.TRASH),
        Folder("Papierkorb/Alt"),
        Folder("Projekte"),
        Folder("Projekte/Prüfung"),
        Folder("Projekte/Prüfung/日本"),
        Folder("Spam", MailFolderSpecialUse.JUNK),
    ];

    /// <summary>
    /// An account with two mailboxes: one is limited to a folder, the other one names a folder for deleted mails.
    /// </summary>
    private static readonly MailAccount ACCOUNT = new(["Projekte/Prüfung"], ["Ablage/Gelöscht"], ["another mailbox"]);

    private static readonly MailAccount PLAIN_ACCOUNT = new([], [], []);

    [TestCase("", ExpectedResult = null)]
    [TestCase("INBOX", ExpectedResult = null)]
    [TestCase("Inbox", ExpectedResult = null)]
    [TestCase("INBOX/Rechnungen", ExpectedResult = null)]
    [TestCase("Ablage", ExpectedResult = null)]
    [TestCase("Archiv/2025", ExpectedResult = null)]
    [TestCase("Gesendet", ExpectedResult = null)]
    [TestCase("Gruppe", ExpectedResult = null, Description = "It holds no mails, but folders.")]
    [TestCase("Projekte/Prüfung/日本", ExpectedResult = null)]
    [TestCase("Ablage/Gelöscht", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Ablage/Gelöscht/Alt", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Alle", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Markiert", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Papierkorb", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Papierkorb/Alt", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Spam", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase(OWN_DELETED_MAILS, ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("projekte", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE, Description = "The case matters for every folder but the inbox.")]
    [TestCase("Gibt es nicht", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    public MailboxChangeStatus? ANewFolderNeedsAPlaceWhereAIStudioMayChangeMails(string parentFolderPath) => FindCreationObstacle(parentFolderPath, "Neu", string.Empty);

    [TestCase("", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Projekte", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Gesendet", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Projekte/Prüfung", ExpectedResult = null)]
    [TestCase("Projekte/Prüfung/日本", ExpectedResult = null)]
    public MailboxChangeStatus? NoFolderComesAboutOutsideTheRoot(string parentFolderPath) => FindCreationObstacle(parentFolderPath, "Neu", "Projekte/Prüfung");

    [TestCase("Projekte", "Abnahme", ExpectedResult = null)]
    [TestCase("Projekte", "Abnahme 2026 (日本) ä ß ş", ExpectedResult = null)]
    [TestCase("Projekte", "Prüfung", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN)]
    [TestCase("Projekte", "PRÜFUNG", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN)]
    [TestCase("Projekte", "Pru\u0308fung", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN, Description = "The same letter, written as two characters.")]
    [TestCase("", "Prüfung", ExpectedResult = null, Description = "Only the folders in the same place matter.")]
    [TestCase("", "inbox", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN)]
    [TestCase("", OWN_DELETED_MAILS, ExpectedResult = MailboxChangeStatus.FOLDER_NAME_RESERVED)]
    [TestCase("Projekte", OWN_DELETED_MAILS, ExpectedResult = MailboxChangeStatus.FOLDER_NAME_RESERVED)]
    [TestCase("Projekte", "mindwork ai studio - deleted mails", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_RESERVED)]
    [TestCase("Projekte", "", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_INVALID)]
    [TestCase("Projekte", "  ", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_INVALID)]
    [TestCase("Projekte", "Eins/Zwei", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_INVALID)]
    [TestCase("Projekte", "Alles*", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_INVALID)]
    public MailboxChangeStatus? ANewFolderNeedsANameOfItsOwn(string parentFolderPath, string name) => FindCreationObstacle(parentFolderPath, name, string.Empty);

    /// <remarks>
    /// Somebody removed the folders which the settings name. A new one in their place would count as them right away.
    /// </remarks>
    [TestCase("", "Ablage", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_RESERVED)]
    [TestCase("", "Projekte", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_RESERVED)]
    [TestCase("", "Gelöscht", ExpectedResult = null)]
    [TestCase("", "Abl", ExpectedResult = null)]
    public MailboxChangeStatus? TheNamesInTheSettingsStayReserved(string parentFolderPath, string name) =>
        MailFolderChangeRules.FindCreationObstacle(parentFolderPath, string.Empty, name, [Folder("INBOX", isInbox: true)], string.Empty, ACCOUNT);

    [Test]
    public void WithoutAHierarchyFoldersLieOnlyAtTheTop()
    {
        IReadOnlyList<MailServerFolder> flatFolders = [Folder("INBOX", isInbox: true) with { DirectorySeparator = '\0' }, Folder("Projekte") with { DirectorySeparator = '\0' }];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailFolderChangeRules.FindCreationObstacle("Projekte", string.Empty, "Neu", flatFolders, string.Empty, PLAIN_ACCOUNT), Is.EqualTo(MailboxChangeStatus.FOLDER_NOT_AVAILABLE));
            Assert.That(MailFolderChangeRules.FindCreationObstacle(string.Empty, string.Empty, "Neu", flatFolders, string.Empty, PLAIN_ACCOUNT), Is.Null);
            Assert.That(MailFolderChangeRules.FindCreationObstacle(string.Empty, string.Empty, "PROJEKTE", flatFolders, string.Empty, PLAIN_ACCOUNT), Is.EqualTo(MailboxChangeStatus.FOLDER_NAME_TAKEN));
        }
    }

    /// <remarks>
    /// Some servers have no place next to the inbox, so the new folder lies inside it although nobody asked for that.
    /// </remarks>
    [TestCase("Rechnungen", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN)]
    [TestCase("Projekte", ExpectedResult = null)]
    public MailboxChangeStatus? TheTopLevelMayLieInsideTheInbox(string name) => MailFolderChangeRules.FindCreationObstacle(string.Empty, "INBOX", name, SERVER_FOLDERS, string.Empty, PLAIN_ACCOUNT);

    [TestCase("INBOX", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME)]
    [TestCase("INBOX/Rechnungen", ExpectedResult = null)]
    [TestCase("Ablage", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME, Description = "The folder for the deleted mails of another mailbox lies inside.")]
    [TestCase("Ablage/Gelöscht", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Ablage/Offen", ExpectedResult = null)]
    [TestCase("Alle", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME)]
    [TestCase("Archiv", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME)]
    [TestCase("Archiv/2025", ExpectedResult = null)]
    [TestCase("Entwürfe", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME)]
    [TestCase("Gesendet", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME)]
    [TestCase("Gruppe", ExpectedResult = null)]
    [TestCase("Gruppe/Intern", ExpectedResult = null)]
    [TestCase("Markiert", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase(OWN_DELETED_MAILS, ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Papierkorb", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Papierkorb/Alt", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Projekte", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME, Description = "Another mailbox is limited to a folder inside.")]
    [TestCase("Projekte/Prüfung", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME)]
    [TestCase("Projekte/Prüfung/日本", ExpectedResult = null)]
    [TestCase("Spam", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    [TestCase("Gibt es nicht", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    public MailboxChangeStatus? AFolderSomebodyReliesOnKeepsItsName(string folderPath) => FindRenamingObstacle(folderPath, "Neu", string.Empty, ACCOUNT);

    [Test]
    public void AFolderWhichContainsTheTrashOrTheFolderOfAIStudioKeepsItsName()
    {
        IReadOnlyList<MailServerFolder> nestedFolders = [..SERVER_FOLDERS, Folder("Konto"), Folder("Konto/Trash", MailFolderSpecialUse.TRASH), Folder("Firma"), Folder($"Firma/{OWN_DELETED_MAILS}")];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailFolderChangeRules.FindRenamingObstacle("Konto", "Neu", nestedFolders, string.Empty, PLAIN_ACCOUNT), Is.EqualTo(MailboxChangeStatus.FOLDER_KEEPS_NAME));
            Assert.That(MailFolderChangeRules.FindRenamingObstacle("Firma", "Neu", nestedFolders, string.Empty, PLAIN_ACCOUNT), Is.EqualTo(MailboxChangeStatus.FOLDER_KEEPS_NAME));
        }
    }

    [TestCase("Projekte/Prüfung", ExpectedResult = MailboxChangeStatus.FOLDER_KEEPS_NAME)]
    [TestCase("Projekte/Prüfung/日本", ExpectedResult = null)]
    [TestCase("Ablage/Offen", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    public MailboxChangeStatus? NoFolderOutsideTheRootGetsAnotherName(string folderPath) => FindRenamingObstacle(folderPath, "Neu", "Projekte/Prüfung", ACCOUNT);

    [TestCase("Erledigt", ExpectedResult = null)]
    [TestCase("offen", ExpectedResult = null, Description = "The same folder may get another case.")]
    [TestCase("Offen", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN, Description = "Nothing would change.")]
    [TestCase("gelöscht", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN)]
    [TestCase("Offen/Alt", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_INVALID)]
    [TestCase(OWN_DELETED_MAILS, ExpectedResult = MailboxChangeStatus.FOLDER_NAME_RESERVED)]
    public MailboxChangeStatus? TheNewNameHasToBeFree(string newName) => FindRenamingObstacle("Ablage/Offen", newName, string.Empty, ACCOUNT);

    [Test]
    public void TheFolderIsFoundUnderTheNameTheServerMadeOfIt()
    {
        var composed = Folder("Projekte/Prüfung");
        var decomposed = Folder("Projekte/Pru\u0308fung");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailFolderChangeRules.FindNamed("Projekte", "Pru\u0308fung", [composed]), Is.EqualTo(composed));
            Assert.That(MailFolderChangeRules.FindNamed("Projekte", "Pru\u0308fung", [composed, decomposed]), Is.EqualTo(decomposed), "The exact name goes first.");
            Assert.That(MailFolderChangeRules.FindNamed(string.Empty, "Prüfung", [composed, decomposed]), Is.Null);
            Assert.That(MailFolderChangeRules.FindNamed("Projekte", "Prüfung 2", [composed, decomposed]), Is.Null);
        }
    }

    private static MailboxChangeStatus? FindCreationObstacle(string parentFolderPath, string name, string rootFolder) => MailFolderChangeRules.FindCreationObstacle(parentFolderPath, string.Empty, name, SERVER_FOLDERS, rootFolder, ACCOUNT);

    private static MailboxChangeStatus? FindRenamingObstacle(string folderPath, string newName, string rootFolder, MailAccount account) => MailFolderChangeRules.FindRenamingObstacle(folderPath, newName, SERVER_FOLDERS, rootFolder, account);

    private static MailServerFolder Folder(string fullName, MailFolderSpecialUse specialUse = MailFolderSpecialUse.NONE, bool isInbox = false, bool canSelect = true)
    {
        var separatorIndex = fullName.LastIndexOf('/');
        return new(fullName, fullName[(separatorIndex + 1)..], separatorIndex < 0 ? string.Empty : fullName[..separatorIndex], '/', specialUse, isInbox, canSelect);
    }
}