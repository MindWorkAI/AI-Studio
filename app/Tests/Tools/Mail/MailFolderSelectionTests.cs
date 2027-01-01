using AIStudio.Tools.Mail;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks which folders of a mailbox the sync works through.
/// </summary>
[TestFixture]
public sealed class MailFolderSelectionTests
{
    private static readonly IReadOnlyList<MailServerFolder> SERVER_FOLDERS =
    [
        Folder("Archive", MailFolderSpecialUse.ARCHIVE),
        Folder("Drafts", MailFolderSpecialUse.DRAFTS),
        Folder("Junk", MailFolderSpecialUse.JUNK),
        Folder("Projects"),
        Folder("Projects/Alpha"),
        Folder("Projects/Alpha/Drafts of the board"),
        Folder("ProjectsOld"),
        Folder("Sent", MailFolderSpecialUse.SENT),
        Folder("Sent/2024"),
        Folder("Starred", MailFolderSpecialUse.FLAGGED),
        Folder("Trash", MailFolderSpecialUse.TRASH),
        Folder("[Gmail]", canSelect: false),
        Folder("[Gmail]/All Mail", MailFolderSpecialUse.ALL),
        Folder("[Gmail]/Important", MailFolderSpecialUse.IMPORTANT),
        Folder("INBOX", isInbox: true),
        Folder("INBOX/Invoices"),
    ];

    private static readonly DateTimeOffset RECEIVED_SINCE = new(2025, 10, 10, 0, 0, 0, TimeSpan.Zero);

    [Test]
    public void TheWholeMailboxLeavesOutWhatWasThrownAway()
    {
        var selection = Select(SERVER_FOLDERS, string.Empty, true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.RootFolderFound, Is.True);
            Assert.That(selection.Folders.Select(folder => folder.FullName), Is.EqualTo(new[]
            {
                "INBOX",
                "Sent",
                "Drafts",
                "Archive",
                "INBOX/Invoices",
                "Projects",
                "Projects/Alpha",
                "Projects/Alpha/Drafts of the board",
                "ProjectsOld",
                "Sent/2024",
                "[Gmail]/All Mail",
            }), "The inbox comes first, then the sent mails and the drafts; the trash, the junk folder, the virtual folders and the grouping folder stay out.");
        }
    }

    [Test]
    public void WithoutTheSentMailsAndDraftsTheWholeMailboxStaysWhole() =>
        Assert.That(Select(SERVER_FOLDERS, string.Empty, false).Folders, Is.EqualTo(Select(SERVER_FOLDERS, string.Empty, true).Folders), "Without a root folder, the sent mails and the drafts belong to the whole mailbox anyway.");

    [Test]
    public void ARootFolderTakesItsSubfoldersAlongAndNothingElse() =>
        Assert.That(Select(SERVER_FOLDERS, "Projects", false).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "Projects", "Projects/Alpha", "Projects/Alpha/Drafts of the board" }), "A folder merely starting with the same name got in.");

    [TestCase(true, new[] { "INBOX", "Sent", "Drafts", "INBOX/Invoices" })]
    [TestCase(false, new[] { "INBOX", "INBOX/Invoices" })]
    public void SentMailsAndDraftsComeAlongFromOutsideTheRootFolderWhenIncluded(bool includeSentAndDrafts, string[] expectedFolders) =>
        Assert.That(Select(SERVER_FOLDERS, "INBOX", includeSentAndDrafts).Folders.Select(folder => folder.FullName), Is.EqualTo(expectedFolders), "The subfolders of the sent mails must stay out, since the server marks only the folder itself.");

    [TestCase(true)]
    [TestCase(false)]
    public void SentMailsAndDraftsBelowTheRootFolderCountOnce(bool includeSentAndDrafts)
    {
        // Some servers keep every folder below the inbox, e.g. Dovecot with the namespace prefix "INBOX.":
        IReadOnlyList<MailServerFolder> serverFolders =
        [
            Folder("INBOX", isInbox: true),
            Folder("INBOX/Drafts", MailFolderSpecialUse.DRAFTS),
            Folder("INBOX/Invoices"),
            Folder("INBOX/Sent", MailFolderSpecialUse.SENT),
        ];

        Assert.That(Select(serverFolders, "INBOX", includeSentAndDrafts).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", "INBOX/Sent", "INBOX/Drafts", "INBOX/Invoices" }));
    }

    [Test]
    public void SentMailsAsRootFolderCountOnce() =>
        Assert.That(Select(SERVER_FOLDERS, "Sent", true).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "Sent", "Drafts", "Sent/2024" }));

    [Test]
    public void FoldersTheServerDoesNotMarkAreNeverToldByTheirNames()
    {
        IReadOnlyList<MailServerFolder> serverFolders = [Folder("INBOX", isInbox: true), Folder("Drafts"), Folder("Sent")];
        Assert.That(Select(serverFolders, "INBOX", true).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX" }), "A server without the special-use marks leaves nothing to tell these folders by.");
    }

    [Test]
    public void TheInboxIsMatchedWhateverItsCase() =>
        Assert.That(Select(SERVER_FOLDERS, "inbox", false).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", "INBOX/Invoices" }));

    [Test]
    public void AVirtualFolderCountsWhenItIsTheRootFolder() =>
        Assert.That(Select(SERVER_FOLDERS, "Starred", false).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "Starred" }));

    [Test]
    public void TheTrashNeverCountsNotEvenAsRootFolder()
    {
        var selection = Select(SERVER_FOLDERS, "Trash", false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Folders, Is.Empty);
            Assert.That(selection.RootFolderFound, Is.True);
        }
    }

    [TestCase('/', "Trash", MailFolderSpecialUse.TRASH)]
    [TestCase('/', "Junk", MailFolderSpecialUse.JUNK)]
    [TestCase('.', "INBOX.Trash", MailFolderSpecialUse.TRASH)]
    [TestCase('/', "INBOX/Junk", MailFolderSpecialUse.JUNK)]
    public void WhatLiesInsideTheTrashOrTheJunkFolderWasThrownAwayAsWell(char separator, string discardedFolder, MailFolderSpecialUse specialUse)
    {
        IReadOnlyList<MailServerFolder> serverFolders =
        [
            Folder("INBOX", isInbox: true, separator: separator),
            Folder(discardedFolder, specialUse, separator: separator),
            Folder($"{discardedFolder}{separator}Old", separator: separator),
            Folder($"{discardedFolder}{separator}Old{separator}2024", separator: separator),
            Folder($"{discardedFolder}{separator}Sent", MailFolderSpecialUse.SENT, separator: separator),
            Folder($"{discardedFolder}ed", separator: separator),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Select(serverFolders, string.Empty, true).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", $"{discardedFolder}ed" }), "A folder whose name merely starts the same is none of them.");
            Assert.That(Select(serverFolders, "INBOX", true).Folders.Select(folder => folder.FullName), Does.Not.Contain($"{discardedFolder}{separator}Sent"), "The folder for sent mails came along from the trash.");
        }
    }

    [Test]
    public void AFolderInsideTheTrashNeverCountsNotEvenAsRootFolder()
    {
        var selection = Select([..SERVER_FOLDERS, Folder("Trash/Old")], "Trash/Old", false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.Folders, Is.Empty);
            Assert.That(selection.RootFolderFound, Is.True);
        }
    }

    [Test]
    public void ATrashTheServerDoesNotMarkIsAFolderLikeAnyOther() =>
        Assert.That(Select([Folder("INBOX", isInbox: true), Folder("Trash"), Folder("Trash/Old")], string.Empty, true).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", "Trash", "Trash/Old" }), "AI Studio guessed by the name.");

    /// <remarks>
    /// The folder of AI Studio stays out without being named, since the mails deleted before the user chose another one still lie there.
    /// </remarks>
    [Test]
    public void MailsWhichTheAIDeletedNeverCount()
    {
        IReadOnlyList<MailServerFolder> serverFolders =
        [
            Folder("INBOX", isInbox: true, separator: '.'),
            Folder("INBOX.Gelöscht", separator: '.'),
            Folder("INBOX.Gelöscht.2026", separator: '.'),
            Folder("INBOX.Gelöschtes", separator: '.'),
            Folder("INBOX.MindWork AI Studio - Deleted Mails", separator: '.'),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Select(serverFolders, string.Empty, true).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", "INBOX.Gelöscht", "INBOX.Gelöscht.2026", "INBOX.Gelöschtes" }));
            Assert.That(Select(serverFolders, string.Empty, true, "INBOX.Gelöscht").Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", "INBOX.Gelöschtes" }));
            Assert.That(Select(serverFolders, string.Empty, true, "INBOX", "INBOX.Papierkorb").Folders.Select(folder => folder.FullName), Does.Contain("INBOX"), "The inbox holds no deleted mails, whatever somebody wrote into the settings.");
        }
    }

    /// <remarks>
    /// Another mailbox of the account may name such a folder. Following it would remove every mail from the index of this one.
    /// </remarks>
    [TestCase("Projects")]
    [TestCase("Projects/Alpha")]
    public void TheRootFolderCountsEvenWhenItHoldsDeletedMails(string rootFolder) =>
        Assert.That(Select(SERVER_FOLDERS, rootFolder, false, "Projects").Folders, Is.EqualTo(Select(SERVER_FOLDERS, rootFolder, false).Folders).And.Not.Empty);

    [Test]
    public void ARootFolderTheServerNoLongerListsIsReported()
    {
        var selection = Select(SERVER_FOLDERS, "Projects/Beta", true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.RootFolderFound, Is.False, "A renamed root folder would read as a mailbox which became empty, even when the sent mails and the drafts are still there.");
            Assert.That(selection.Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "Sent", "Drafts" }));
        }
    }

    [Test]
    public void AServerWithoutHierarchyHasNoSubfolders()
    {
        IReadOnlyList<MailServerFolder> flatFolders = [Folder("Projects", separator: '\0'), Folder("Projects.Alpha", separator: '\0')];
        Assert.That(Select(flatFolders, "Projects", true).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "Projects" }));
    }

    /// <remarks>
    /// The sent mails come first during a sync, but new mails arrive in the folder the user chose.
    /// </remarks>
    [TestCase("", ExpectedResult = "INBOX")]
    [TestCase("inbox", ExpectedResult = "INBOX")]
    [TestCase("Projects", ExpectedResult = "Projects")]
    [TestCase("[Gmail]", ExpectedResult = "Sent", Description = "The folder itself holds no mails, so the first one of the sync has to do.")]
    [TestCase("Projects/Beta", ExpectedResult = "Sent")]
    public string? TheFolderWhereNewMailsArriveIsWatched(string rootFolder) => Select(SERVER_FOLDERS, rootFolder, true).FindFolderToWatch(rootFolder)?.FullName;

    [Test]
    public void WithoutAnyFolderThereIsNothingToWatch() =>
        Assert.That(Select([], string.Empty, true).FindFolderToWatch(string.Empty), Is.Null);

    [TestCase(MailFolderSpecialUse.DRAFTS, false)]
    [TestCase(MailFolderSpecialUse.SENT, true)]
    [TestCase(MailFolderSpecialUse.ALL, true)]
    [TestCase(MailFolderSpecialUse.NONE, true)]
    public void OnlyDraftsCountWhateverTheirAge(MailFolderSpecialUse specialUse, bool keepsThePeriod)
    {
        var expected = keepsThePeriod ? RECEIVED_SINCE : (DateTimeOffset?)null;
        Assert.That(MailFolderSelection.GetReceivedSince(Folder("Folder", specialUse), RECEIVED_SINCE), Is.EqualTo(expected));
    }

    [Test]
    public void AMailboxWithoutPeriodKeepsAllMailsOfEveryFolder() =>
        Assert.That(MailFolderSelection.GetReceivedSince(Folder("INBOX", isInbox: true), null), Is.Null);

    /// <remarks>
    /// Only the sent mails and the drafts come into the index from outside the root folder. AI Studio reads them, but changes nothing there.
    /// </remarks>
    [TestCase("Projekte/Prüfung März", MailFolderSpecialUse.NONE, "Projekte", ExpectedResult = true)]
    [TestCase("Gesendet", MailFolderSpecialUse.SENT, "", ExpectedResult = true)]
    [TestCase("Gesendet", MailFolderSpecialUse.SENT, "Projekte", ExpectedResult = false)]
    [TestCase("Entwürfe", MailFolderSpecialUse.DRAFTS, "Projekte", ExpectedResult = false)]
    [TestCase("Projekte/Gesendet", MailFolderSpecialUse.SENT, "Projekte", ExpectedResult = true)]
    [TestCase("ProjekteAlt", MailFolderSpecialUse.SENT, "Projekte", ExpectedResult = false)]
    [TestCase("projekte/Gesendet", MailFolderSpecialUse.SENT, "Projekte", ExpectedResult = false)]
    [TestCase("INBOX.Gesendet", MailFolderSpecialUse.SENT, "inbox", ExpectedResult = true)]
    [TestCase("Gesendet", MailFolderSpecialUse.SENT, "Gesendet", ExpectedResult = true)]
    public bool AFolderOfTheIndexLiesWithinTheRootFolder(string folderPath, MailFolderSpecialUse specialUse, string rootFolder) => MailFolderSelection.IsWithinRoot(folderPath, specialUse, rootFolder);

    private static MailFolderSelection Select(IReadOnlyList<MailServerFolder> serverFolders, string rootFolder, bool includeSentAndDrafts, params string[] deletionFolders) => MailFolderSelection.Select(serverFolders, rootFolder, includeSentAndDrafts, deletionFolders);

    private static MailServerFolder Folder(string fullName, MailFolderSpecialUse specialUse = MailFolderSpecialUse.NONE, bool isInbox = false, bool canSelect = true, char separator = '/')
    {
        var separatorIndex = separator is '\0' ? -1 : fullName.LastIndexOf(separator);
        var parentFullName = separatorIndex < 0 ? string.Empty : fullName[..separatorIndex];
        var name = separatorIndex < 0 ? fullName : fullName[(separatorIndex + 1)..];
        return new(fullName, name, parentFullName, separator, specialUse, isInbox, canSelect);
    }
}