using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks which folder takes the mails the AI deletes, and which folders never can.
/// </summary>
[TestFixture]
public sealed class MailDeletionFolderTests
{
    private const string DEFAULT = MailDeletionFolder.DEFAULT_NAME;

    private static readonly DataSourceMailbox MAILBOX = new()
    {
        Id = "5e1d3c7a-9b2f-4a6e-8d4c-7f0a1b2c3d4e",
        Host = "imap.example.org",
        Username = "erika.musterfrau@example.org",
        RootFolder = "Projekte/Prüfung",
    };

    private static readonly MailAccount ACCOUNT = MailAccount.Of(MAILBOX, []);

    private static readonly IReadOnlyList<MailServerFolder> SERVER_FOLDERS =
    [
        Folder("INBOX", isInbox: true),
        Folder("INBOX/Rechnungen"),
        Folder("Archiv", MailFolderSpecialUse.ARCHIVE),
        Folder("Entwürfe", MailFolderSpecialUse.DRAFTS),
        Folder("Gesendet", MailFolderSpecialUse.SENT),
        Folder("Gruppe", canSelect: false),
        Folder("Markiert", MailFolderSpecialUse.FLAGGED),
        Folder("Papierkorb", MailFolderSpecialUse.TRASH),
        Folder("Papierkorb/Alt"),
        Folder("Projekte"),
        Folder("Projekte/Prüfung"),
        Folder("Projekte/Prüfung/März"),
        Folder("Spam", MailFolderSpecialUse.JUNK),
        Folder("Spam/Alt"),
        Folder("Wichtig", MailFolderSpecialUse.IMPORTANT),
    ];

    [TestCase("INBOX", ExpectedResult = false)]
    [TestCase("INBOX/Rechnungen", ExpectedResult = true)]
    [TestCase("Archiv", ExpectedResult = true)]
    [TestCase("Entwürfe", ExpectedResult = false)]
    [TestCase("Gesendet", ExpectedResult = false)]
    [TestCase("Gruppe", ExpectedResult = false)]
    [TestCase("Markiert", ExpectedResult = false)]
    [TestCase("Papierkorb", ExpectedResult = true)]
    [TestCase("Papierkorb/Alt", ExpectedResult = true)]
    [TestCase("Projekte", ExpectedResult = false, Description = "The folder to which the mailbox is limited lies inside.")]
    [TestCase("Projekte/Prüfung", ExpectedResult = false)]
    [TestCase("Projekte/Prüfung/März", ExpectedResult = true)]
    [TestCase("Spam", ExpectedResult = false)]
    [TestCase("Spam/Alt", ExpectedResult = false)]
    [TestCase("Wichtig", ExpectedResult = false)]
    public bool NotEveryFolderTakesDeletedMails(string folderPath) => IsSuitable(folderPath, SERVER_FOLDERS);

    /// <remarks>
    /// A mail in any other folder would still turn up in the one which shows all mails, and the AI would find it there.
    /// </remarks>
    [TestCase("Alle Nachrichten", ExpectedResult = false)]
    [TestCase("INBOX/Rechnungen", ExpectedResult = false)]
    [TestCase("Papierkorb", ExpectedResult = true)]
    [TestCase("Papierkorb/Alt", ExpectedResult = true)]
    public bool OnlyTheTrashWillDoNextToAFolderWithAllMails(string folderPath) => IsSuitable(folderPath, [..SERVER_FOLDERS, Folder("Alle Nachrichten", MailFolderSpecialUse.ALL)]);

    [Test]
    public void AFolderWithAllMailsNeedsAChoice()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailDeletionFolder.NeedsChoice(SERVER_FOLDERS), Is.False);
            Assert.That(MailDeletionFolder.NeedsChoice([..SERVER_FOLDERS, Folder("Alle Nachrichten", MailFolderSpecialUse.ALL)]), Is.True);
        }
    }

    [Test]
    public void TheFolderOfAIStudioIsFoundByItsName()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailDeletionFolder.Find(SERVER_FOLDERS, string.Empty), Is.Null);
            Assert.That(MailDeletionFolder.Find([Folder("INBOX", isInbox: true), Folder($"INBOX/{DEFAULT}")], string.Empty)?.FullName, Is.EqualTo($"INBOX/{DEFAULT}"), "Some servers have no folders next to the inbox.");
            Assert.That(MailDeletionFolder.Find([..SERVER_FOLDERS, Folder($"Papierkorb/{DEFAULT}")], string.Empty), Is.Null, "Somebody threw it away.");
            Assert.That(MailDeletionFolder.Find([Folder($"Archiv/{DEFAULT}"), Folder(DEFAULT)], string.Empty)?.FullName, Is.EqualTo(DEFAULT), "The topmost one counts.");
            Assert.That(MailDeletionFolder.Find([Folder($"{DEFAULT} (old)")], string.Empty), Is.Null);
        }
    }

    [Test]
    public void AChosenFolderIsFoundByItsPathAlone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailDeletionFolder.Find([..SERVER_FOLDERS, Folder(DEFAULT)], "Papierkorb")?.FullName, Is.EqualTo("Papierkorb"));
            Assert.That(MailDeletionFolder.Find([..SERVER_FOLDERS, Folder(DEFAULT)], "Gelöscht"), Is.Null, "Mails must not end up in a folder the user did not choose.");
        }
    }

    [Test]
    public void MailboxesOfTheSameAccountShareItsFolders()
    {
        DataSourceMailbox[] mailboxes =
        [
            MAILBOX with { RootFolder = "Alt", DeletionFolder = "Alt" },
            MAILBOX with { Id = "1", Host = "IMAP.example.org.", Username = " Erika.Musterfrau@example.org", RootFolder = "INBOX", DeletionFolder = "Papierkorb" },
            MAILBOX with { Id = "2", RootFolder = string.Empty, DeletionFolder = "Gelöscht" },
            MAILBOX with { Id = "3", Host = "imap.example.com", RootFolder = "Fremd", DeletionFolder = "Fremd" },
            MAILBOX with { Id = "4", Username = "max.mustermann@example.org", RootFolder = "Fremd", DeletionFolder = "Fremd" },
        ];

        var account = MailAccount.Of(MAILBOX, mailboxes);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(account.RootFolders, Is.EqualTo(new[] { "INBOX", "Projekte/Prüfung" }), "The settings given count, not the stored ones of the same mailbox.");
            Assert.That(account.DeletionFolders, Is.EqualTo(new[] { "Gelöscht", "Papierkorb" }));
            Assert.That(account.OtherMailboxIds, Is.EqualTo(new[] { "1", "2" }));
        }
    }

    private static bool IsSuitable(string folderPath, IReadOnlyList<MailServerFolder> serverFolders) => MailDeletionFolder.IsSuitable(serverFolders.Single(folder => folder.FullName == folderPath), serverFolders, ACCOUNT);

    private static MailServerFolder Folder(string fullName, MailFolderSpecialUse specialUse = MailFolderSpecialUse.NONE, bool isInbox = false, bool canSelect = true)
    {
        var separatorIndex = fullName.LastIndexOf('/');
        return new(fullName, fullName[(separatorIndex + 1)..], separatorIndex < 0 ? string.Empty : fullName[..separatorIndex], '/', specialUse, isInbox, canSelect);
    }
}