using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks when a sync may leave out the folders of a mailbox which did not change, and which ones these are.
/// </summary>
/// <remarks>
/// A folder taken for unchanged by mistake hides its new mails until the next full pass. One opened
/// without need costs a few commands. So whatever is not certain has to count as changed.
/// </remarks>
[TestFixture]
public sealed class MailboxBaselineTests
{
    private static readonly DateTimeOffset LAST_FULL_PASS = new(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);

    private static readonly MailboxBaselineScope SCOPE = new("SIGNATURE", string.Empty, true, MailboxMaxAge.LAST_12_MONTHS, string.Empty);

    private static readonly MailServerFolder FOLDER = new("Entwürfe", "Entwürfe", string.Empty, '/', MailFolderSpecialUse.DRAFTS, false, true);

    private static readonly MailFolderState STATE = new(7, 4392, 715194045007, 231, 12);

    private static readonly MailFolderRecord STORED = new("Entwürfe", MailFolderSpecialUse.DRAFTS, 7, 4392, 715194045007, 231, 12, LAST_FULL_PASS);

    private static readonly MailboxBaseline BASELINE = CreateBaseline(STATE);

    private static readonly MailFolderState?[] CHANGED_STATES =
    [
        STATE with { UidValidity = 8 },
        STATE with { UidNext = 4393 },
        STATE with { HighestModSeq = 715194045008 },
        STATE with { HighestModSeq = null },
        STATE with { MessageCount = 230 },
        STATE with { UnseenCount = 11 },
        null,
    ];

    private static readonly MailFolderRecord?[] UNFIT_RECORDS =
    [
        null,
        STORED with { InitialSyncCompletedUtc = null },
        STORED with { UidValidity = 6 },
        STORED with { SpecialUse = MailFolderSpecialUse.NONE },
    ];

    [Test]
    public void OnlyARunNobodyAskedForLeavesFoldersOut()
    {
        var partialPasses = Enum.GetValues<DataSourceEmbeddingRefreshMode>().Where(refreshMode => BASELINE.AllowsPartialPass(refreshMode, SCOPE, LAST_FULL_PASS.AddMinutes(16)));
        Assert.That(partialPasses, Is.EquivalentTo(new[] { DataSourceEmbeddingRefreshMode.INTERVAL_CHECK, DataSourceEmbeddingRefreshMode.SERVER_NOTIFICATION, DataSourceEmbeddingRefreshMode.CONTINUATION,DataSourceEmbeddingRefreshMode.TOOL_REQUEST }));
    }

    [TestCase(0, ExpectedResult = true)]
    [TestCase(59, ExpectedResult = true)]
    [TestCase(60, ExpectedResult = false)]
    [TestCase(600, ExpectedResult = false)]
    [TestCase(-1, ExpectedResult = false, Description = "The clock was set back.")]
    public bool EveryHourAFullPassIsDue(int minutesSinceLastFullPass) => BASELINE.AllowsPartialPass(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK, SCOPE, LAST_FULL_PASS.AddMinutes(minutesSinceLastFullPass));

    [Test]
    public void OtherSettingsNeedAFullPass()
    {
        MailboxBaselineScope[] otherScopes =
        [
            SCOPE with { EmbeddingSignature = "ANOTHER SIGNATURE" },
            SCOPE with { RootFolder = "INBOX" },
            SCOPE with { IncludeSentAndDrafts = false },
            SCOPE with { MaxAge = MailboxMaxAge.ALL },
            SCOPE with { DeletionFolders = "Papierkorb" },
        ];

        using (Assert.EnterMultipleScope())
            foreach (var scope in otherScopes)
                Assert.That(BASELINE.AllowsPartialPass(DataSourceEmbeddingRefreshMode.INTERVAL_CHECK, scope, LAST_FULL_PASS.AddMinutes(16)), Is.False, scope.ToString());
    }

    [Test]
    public void TheScopeComesFromTheSettingsOfTheMailbox()
    {
        var mailbox = new DataSourceMailbox { RootFolder = "INBOX/Główny", IncludeSentAndDrafts = false, MaxAge = MailboxMaxAge.LAST_24_MONTHS };
        var account = new MailAccount(["INBOX/Główny"], ["Gelöscht", "Papierkorb"], []);
        Assert.That(MailboxBaselineScope.Of(mailbox, account, "SIGNATURE"), Is.EqualTo(new MailboxBaselineScope("SIGNATURE", "INBOX/Główny", false, MailboxMaxAge.LAST_24_MONTHS, "Gelöscht\nPapierkorb")));
    }

    [Test]
    public void TheScopePicksTheFoldersWithoutThoseForDeletedMails()
    {
        MailServerFolder[] serverFolders = [FOLDER, FOLDER with { FullName = "Gelöscht", Name = "Gelöscht", SpecialUse = MailFolderSpecialUse.NONE }, FOLDER with { FullName = "Projekte", Name = "Projekte", SpecialUse = MailFolderSpecialUse.NONE }];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SCOPE.SelectFolders(serverFolders).Folders, Has.Count.EqualTo(3));
            Assert.That((SCOPE with { DeletionFolders = "Gelöscht\nPapierkorb" }).SelectFolders(serverFolders).Folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "Entwürfe", "Projekte" }));
        }
    }

    [Test]
    public void AFolderWhichStandsAsBeforeIsUnchanged() =>
        Assert.That(BASELINE.FindUnchanged(FOLDER, STATE with { }, STORED), Is.EqualTo(new MailFolderBaseline(STATE, 230)));

    [TestCaseSource(nameof(CHANGED_STATES))]
    public void AnyOtherValueIsAChange(MailFolderState? state) =>
        Assert.That(BASELINE.FindUnchanged(FOLDER, state, STORED), Is.Null);

    [Test]
    public void AServerWithoutChangeTrackingIsComparedByTheOtherValues()
    {
        var state = STATE with { HighestModSeq = null };
        var baseline = CreateBaseline(state);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(baseline.FindUnchanged(FOLDER, state, STORED), Is.Not.Null);
            Assert.That(baseline.FindUnchanged(FOLDER, state with { UnseenCount = 13 }, STORED), Is.Null);
        }
    }

    [Test]
    public void WithoutUidNextAFolderIsNeverUnchanged()
    {
        var state = STATE with { UidNext = null };
        Assert.That(CreateBaseline(state).FindUnchanged(FOLDER, state, STORED), Is.Null, "One mail which arrived and one which went leave the count as it was.");
    }

    [Test]
    public void AFolderNobodyKnewYetIsAChange()
    {
        var folder = FOLDER with { FullName = "日本", Name = "日本" };
        Assert.That(BASELINE.FindUnchanged(folder, STATE, STORED with { Path = "日本" }), Is.Null);
    }

    /// <remarks>
    /// Between two runs, only what is certainly a change asks for the next one.
    /// </remarks>
    [Test]
    public void AComparisonTellsWhatIsCertain()
    {
        var stateWithoutChangeTracking = STATE with { HighestModSeq = null };
        var baselineWithoutChangeTracking = CreateBaseline(stateWithoutChangeTracking);
        var stateWithoutUidNext = STATE with { UidNext = null };
        var baselineWithoutUidNext = CreateBaseline(stateWithoutUidNext);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BASELINE.Compare("Entwürfe", STATE with { }), Is.EqualTo(MailFolderComparison.UNCHANGED));
            Assert.That(BASELINE.Compare("Entwürfe", STATE with { UnseenCount = 11 }), Is.EqualTo(MailFolderComparison.CHANGED));
            Assert.That(BASELINE.Compare("日本", STATE), Is.EqualTo(MailFolderComparison.CHANGED), "A new folder.");
            Assert.That(BASELINE.Compare("Entwürfe", null), Is.EqualTo(MailFolderComparison.UNKNOWN));
            Assert.That(baselineWithoutChangeTracking.Compare("Entwürfe", stateWithoutChangeTracking), Is.EqualTo(MailFolderComparison.UNCHANGED));
            Assert.That(baselineWithoutChangeTracking.Compare("Entwürfe", stateWithoutChangeTracking with { UnseenCount = 11 }), Is.EqualTo(MailFolderComparison.ONLY_READ_STATUS_CHANGED));
            Assert.That(baselineWithoutChangeTracking.Compare("Entwürfe", stateWithoutChangeTracking with { UnseenCount = 13, UidNext = 4393, MessageCount = 232 }), Is.EqualTo(MailFolderComparison.CHANGED), "A new mail, which nobody read yet.");
            Assert.That(baselineWithoutUidNext.Compare("Entwürfe", stateWithoutUidNext), Is.EqualTo(MailFolderComparison.UNKNOWN));
            Assert.That(baselineWithoutUidNext.Compare("Entwürfe", stateWithoutUidNext with { MessageCount = 232 }), Is.EqualTo(MailFolderComparison.CHANGED));
        }
    }

    [TestCaseSource(nameof(UNFIT_RECORDS))]
    public void AFolderTheIndexDoesNotHoldAsItStandsIsOpened(MailFolderRecord? storedFolder) =>
        Assert.That(BASELINE.FindUnchanged(FOLDER, STATE, storedFolder), Is.Null, "The index may have been discarded since the last run.");

    private static MailboxBaseline CreateBaseline(MailFolderState state) => new(SCOPE, LAST_FULL_PASS, new Dictionary<string, MailFolderBaseline>(StringComparer.Ordinal)
    {
        [FOLDER.FullName] = new(state, 230),
    });
}