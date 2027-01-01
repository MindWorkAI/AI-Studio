using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks in which folders a change touches a mail, and when the index forgets it.
/// </summary>
[TestFixture]
public sealed class MailChangePlanTests
{
    private const string MAIL_ID = "a mail";

    private static readonly DateTimeOffset RECEIVED_SINCE = new(2026, 1, 15, 13, 30, 0, TimeSpan.Zero);

    private static readonly ChangeableMailFolders FOLDERS = ChangeableMailFolders.FromIndex(
        [
            Folder("INBOX"),
            Folder("Archiv/2025"),
            Folder("Prüfung März"),
            Folder("Entwürfe", MailFolderSpecialUse.DRAFTS),
            Folder("Alle Nachrichten", MailFolderSpecialUse.ALL),
        ],
        string.Empty);

    /// <remarks>
    /// Copies in other folders were put there on purpose, so they stay.
    /// </remarks>
    [TestCase("INBOX|Archiv/2025|Alle Nachrichten", null, ExpectedResult = "INBOX")]
    [TestCase("Alle Nachrichten|Archiv/2025", null, ExpectedResult = "Archiv/2025")]
    [TestCase("Alle Nachrichten", null, ExpectedResult = "Alle Nachrichten")]
    [TestCase("INBOX|Archiv/2025", "Archiv/2025", ExpectedResult = "Archiv/2025")]
    [TestCase("Archiv/2025|Prüfung März", null, ExpectedResult = "Archiv/2025")]
    [TestCase("INBOX", "Archiv/2025", ExpectedResult = "NOT_FOUND")]
    [TestCase("Prüfung März", null, ExpectedResult = "ALREADY_DONE")]
    [TestCase("Papierkorb", null, ExpectedResult = "NOT_FOUND")]
    public string AMailMovesOutOfASingleFolder(string folderPaths, string? sourceFolderPath)
    {
        var plan = Plan(MailChangeAction.MoveTo("Prüfung März"), Mail(folderPaths.Split('|')), sourceFolderPath);
        return plan.Steps.Count is 0 ? plan.Settled[MAIL_ID].ToString() : plan.Steps.Single().FolderPath;
    }

    [Test]
    public void AMailWhichLiesTwiceInTheSameFolderMovesAsAWhole()
    {
        var mail = new MailPlaces(MAIL_ID, RECEIVED_SINCE, [new("INBOX", 3, default), new("INBOX", 8, default)]);
        Assert.That(Plan(MailChangeAction.MoveTo("Prüfung März"), mail).Steps.Single().Items.Select(item => item.Uid), Is.EqualTo(new[] { 3, 8 }));
    }

    [TestCase("INBOX|Alle Nachrichten", ExpectedResult = false)]
    [TestCase("INBOX|Prüfung März", ExpectedResult = false)]
    [TestCase("INBOX|Archiv/2025", ExpectedResult = true)]
    public bool OnlyAnotherFolderOfTheUserCountsAsElsewhere(string folderPaths) =>
        Plan(MailChangeAction.MoveTo("Prüfung März"), Mail(folderPaths.Split('|'))).Steps.Single().Items.Single().LiesElsewhere;

    /// <remarks>
    /// Or else the AI would still find the mail. A virtual folder may show it in the folder for deleted mails as well, so taking it out there could move it a second time.
    /// </remarks>
    [TestCase("INBOX|Archiv/2025|Alle Nachrichten", null, ExpectedResult = "INBOX|Archiv/2025")]
    [TestCase("Alle Nachrichten", null, ExpectedResult = "Alle Nachrichten")]
    [TestCase("INBOX|Archiv/2025", "Archiv/2025", ExpectedResult = "Archiv/2025")]
    [TestCase("INBOX|Alle Nachrichten", "Alle Nachrichten", ExpectedResult = "Alle Nachrichten")]
    [TestCase("INBOX", "Archiv/2025", ExpectedResult = "NOT_FOUND")]
    [TestCase("Papierkorb", null, ExpectedResult = "NOT_FOUND")]
    public string ADeletedMailLeavesEveryFolderItWasPickedFrom(string folderPaths, string? sourceFolderPath)
    {
        var plan = Plan(MailChangeAction.Delete(), Mail(folderPaths.Split('|')), sourceFolderPath);
        return plan.Steps.Count is 0 ? plan.Settled[MAIL_ID].ToString() : string.Join('|', plan.Steps.Select(step => step.FolderPath));
    }

    [Test]
    public void ADeletionIsNeverTakenForDoneWhateverTheFlags()
    {
        var plan = Plan(MailChangeAction.Delete(), Mail(["INBOX"], RECEIVED_SINCE.AddYears(-1), true));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.AlreadyDoneMailIds, Is.Empty);
            Assert.That(plan.Steps.Single().Items.Single().LeavesIndex, Is.False, "That a deleted mail leaves the index is no news.");
        }
    }

    [Test]
    public void MarkingReachesEveryFolder()
    {
        var plan = Plan(MailChangeAction.Mark(true, null), Mail("INBOX", "Archiv/2025", "Alle Nachrichten"));
        Assert.That(plan.Steps.Select(step => step.FolderPath), Is.EquivalentTo(new[] { "INBOX", "Archiv/2025", "Alle Nachrichten" }));
    }

    /// <remarks>
    /// Drafts stay in the index however old they are, and so do flagged mails.
    /// </remarks>
    [TestCase("Entwürfe", "INBOX", false, ExpectedResult = true)]
    [TestCase("Entwürfe", "INBOX", true, ExpectedResult = false)]
    [TestCase("INBOX", "Entwürfe", true, ExpectedResult = false)]
    [TestCase("INBOX|Archiv/2025", "Prüfung März", false, ExpectedResult = false)]
    public bool AnOldMailMayLeaveTheIndexWithAMove(string folderPaths, string targetFolderPath, bool isFlagged) =>
        Plan(MailChangeAction.MoveTo(targetFolderPath), Mail(folderPaths.Split('|'), RECEIVED_SINCE.AddYears(-1), isFlagged)).Steps.Single().Items.Single().LeavesIndex;

    [TestCase(false, ExpectedResult = true)]
    [TestCase(true, ExpectedResult = false)]
    [TestCase(null, ExpectedResult = false)]
    public bool AnOldMailLeavesTheIndexOnlyWithItsFlag(bool? setFlagged) =>
        Plan(MailChangeAction.Mark(true, setFlagged), Mail(["INBOX"], RECEIVED_SINCE.AddYears(-1), true)).Steps.Single().Items.Single().LeavesIndex;

    /// <remarks>
    /// The server compares days, whatever the time.
    /// </remarks>
    [Test]
    public void AMailOfTheFirstDayBelongsIntoTheIndex()
    {
        var inbox = Folder("INBOX");
        var startOfDay = new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailChangePlan.BelongsIntoIndex(inbox, startOfDay, false, RECEIVED_SINCE), Is.True);
            Assert.That(MailChangePlan.BelongsIntoIndex(inbox, startOfDay.AddSeconds(-1), false, RECEIVED_SINCE), Is.False);
            Assert.That(MailChangePlan.BelongsIntoIndex(inbox, startOfDay.AddSeconds(-1), true, RECEIVED_SINCE), Is.True);
            Assert.That(MailChangePlan.BelongsIntoIndex(inbox, startOfDay.AddYears(-9), false, null), Is.True);
        }
    }

    private static MailChangePlan Plan(MailChangeAction action, MailPlaces mail, string? sourceFolderPath = null) =>
        MailChangePlan.Create([MAIL_ID], [mail], action, FOLDERS, sourceFolderPath is null ? null : [sourceFolderPath], RECEIVED_SINCE);

    private static MailPlaces Mail(params string[] folderPaths) => Mail(folderPaths, RECEIVED_SINCE, false);

    private static MailPlaces Mail(string[] folderPaths, DateTimeOffset receivedAt, bool isFlagged) =>
        new(MAIL_ID, receivedAt, folderPaths.Select((path, index) => new MailLocationRecord(path, index + 1, new(false, isFlagged, false))).ToList());

    private static MailFolderRecord Folder(string path, MailFolderSpecialUse specialUse = MailFolderSpecialUse.NONE) => new(path, specialUse, 7, null, null, null, null, null);
}