using System.Collections.Concurrent;
using System.Diagnostics;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that a change on the server asks for a run soon, that nothing else does, and what becomes of the connection.
/// </summary>
/// <remarks>
/// A connection to a mail server is the only thing AI Studio keeps open for days. One nobody closes
/// anymore counts against the limit of the account, and one which signs in again and again may lock it.
/// </remarks>
[TestFixture]
public sealed class MailboxWatchTests
{
    private const string BASIC_CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE UNSELECT IDLE";

    private const string CAPABILITIES = $"{BASIC_CAPABILITIES} LIST-EXTENDED LIST-STATUS CONDSTORE";

    private static readonly DataSourceMailbox MAILBOX = new()
    {
        Id = "5b7d9f1a-3c5e-4a7b-9d1f-6e8a0c2b4d6f",
        Host = "imap.example.org",
        Username = "erika.musterfrau@example.org",
    };

    private static readonly MailboxWatchTimings LONG_WAITS = new(TimeSpan.FromMinutes(16))
    {
        GatheringTime = TimeSpan.FromMilliseconds(10),
        AnnouncementDistance = TimeSpan.FromMilliseconds(10),
    };

    private static readonly MailboxWatchTimings SHORT_WAITS = LONG_WAITS with { WaitDuration = TimeSpan.FromMilliseconds(50) };

    [TestCase(CAPABILITIES)]
    [TestCase(BASIC_CAPABILITIES)]
    public async Task ANewMailAsksForOneRun(string capabilities)
    {
        await using var test = new WatchTest(capabilities, LONG_WAITS);
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);
        test.Inbox.Add("invitation", string.Empty);
        server.Announce("* 3 EXISTS");

        await WaitForIdleAsync(server, 2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.RequestedRuns, Is.EqualTo(new[] { DataSourceEmbeddingRefreshMode.SERVER_NOTIFICATION }));
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, DateTimeOffset.UtcNow), Is.False);
            Assert.That(server.IsClosed, Is.False, "The run which follows needs the connection.");
        }
    }

    /// <remarks>
    /// Who deletes a mail does not want the AI to find it anymore. It is no less urgent than a new one.
    /// </remarks>
    [TestCase(CAPABILITIES)]
    [TestCase(BASIC_CAPABILITIES)]
    public async Task ADeletedMailAsksForOneRun(string capabilities)
    {
        await using var test = new WatchTest(capabilities, LONG_WAITS);
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);
        test.Inbox.Remove("offer");
        server.Announce("* 1 EXPUNGE");

        await WaitForIdleAsync(server, 2);
        Assert.That(test.RequestedRuns, Is.EqualTo(new[] { DataSourceEmbeddingRefreshMode.SERVER_NOTIFICATION }));
    }

    [Test]
    public async Task UntilTheRunComesNothingElseIsAskedFor()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);
        test.Inbox.Add("invitation");
        server.Announce("* 3 EXISTS");
        await WaitForIdleAsync(server, 2);
        test.Inbox.Add("reminder");
        server.Announce("* 4 EXISTS");
        await WaitForIdleAsync(server, 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.RequestedRuns, Has.Count.EqualTo(1), "The run finds both mails.");
            Assert.That(CountCommands(server, "LIST"), Is.EqualTo(1), "There is nothing left to find out.");
        }
    }

    [Test]
    public async Task AnAnnouncementWithoutAChangeAsksForNothing()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);
        server.Announce(@"* 1 FETCH (FLAGS (\Seen))");

        await WaitForIdleAsync(server, 2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(CountCommands(server, "LIST"), Is.EqualTo(1));
            Assert.That(test.RequestedRuns, Is.Empty);
        }
    }

    /// <remarks>
    /// The server announces nothing about any folder but the open one, and some announce nothing at all.
    /// </remarks>
    [Test]
    public async Task ChangesInOtherFoldersAreFoundAfterEveryWait()
    {
        await using var test = new WatchTest(CAPABILITIES, SHORT_WAITS);
        await test.KeepAsync();
        await ScriptedImapServer.WaitUntilAsync(() => !test.UpToDateReports.IsEmpty, "the watch finds everything unchanged");
        test.Projects.Add("invitation");

        await ScriptedImapServer.WaitUntilAsync(() => !test.RequestedRuns.IsEmpty, "the watch asks for a run");
        Assert.That(test.RequestedRuns, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task AFolderWhichComesOrGoesIsAChange([Values] bool isNew)
    {
        await using var test = new WatchTest(CAPABILITIES, SHORT_WAITS);
        await test.KeepAsync();
        if (isNew)
            test.Mailbox.AddFolder("Archiv");
        else
            test.Mailbox.DeleteFolder(test.Projects);

        await ScriptedImapServer.WaitUntilAsync(() => !test.RequestedRuns.IsEmpty, "the watch asks for a run");
        Assert.That(test.RequestedRuns, Has.Count.EqualTo(1));
    }

    /// <remarks>
    /// Such a server takes one command per folder, which adds up with many folders.
    /// </remarks>
    [Test]
    public async Task WithoutListStatusTheOtherFoldersFollowWithinTheSyncInterval()
    {
        await using var test = new WatchTest(BASIC_CAPABILITIES, SHORT_WAITS);
        var recentlyCompared = await test.KeepAsync();
        await WaitForIdleAsync(recentlyCompared, 3);
        var reportsAfterTheInboxAlone = test.UpToDateReports.Count;
        await test.Watches.EndAsync(MAILBOX.Id);

        var longAgoCompared = await test.KeepAsync(comparedUtc: DateTimeOffset.UtcNow - LONG_WAITS.SyncInterval);
        await WaitForIdleAsync(longAgoCompared, 3);
        await test.Watches.EndAsync(MAILBOX.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CountCommands(recentlyCompared, "STATUS INBOX"), Is.GreaterThanOrEqualTo(2));
            Assert.That(CountCommands(recentlyCompared, "STATUS Projekte"), Is.Zero);
            Assert.That(CountCommands(recentlyCompared, "LIST"), Is.Zero);
            Assert.That(reportsAfterTheInboxAlone, Is.Zero, "Nobody knows how the other folders stand.");
            Assert.That(CountCommands(longAgoCompared, "STATUS INBOX"), Is.GreaterThanOrEqualTo(2));
            Assert.That(CountCommands(longAgoCompared, "STATUS Projekte"), Is.EqualTo(1));
            Assert.That(test.UpToDateReports, Has.Count.EqualTo(1));
        }
    }

    [TestCase(BASIC_CAPABILITIES + " LIST-EXTENDED LIST-STATUS", 0, Description = "The run would have to ask about every mail of the folder.")]
    [TestCase(CAPABILITIES, 1)]
    public async Task AMailSomebodyReadWaitsWhenTheServerDoesNotTellWhichOne(string capabilities, int expectedRuns)
    {
        await using var test = new WatchTest(capabilities, SHORT_WAITS);
        test.Projects.Add("invitation", string.Empty);
        var server = await test.KeepAsync();
        test.Projects.SetFlags("invitation", @"\Seen");
        await ScriptedImapServer.WaitUntilAsync(() => !test.Watches.IsUpToDate(MAILBOX.Id, DateTimeOffset.UtcNow), "the watch notices that something changed");
        await WaitForIdleAsync(server, CountCommands(server, "IDLE") + 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.RequestedRuns, Has.Count.EqualTo(expectedRuns));
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, DateTimeOffset.UtcNow), Is.False, "The next sync at the interval has something to find out.");
        }
    }

    [Test]
    public async Task AWatchKnowsForOneSyncIntervalThatNothingChanged()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        var comparedUtc = DateTimeOffset.UtcNow;
        await test.KeepAsync(comparedUtc: comparedUtc, lastFullPassUtc: comparedUtc.AddMinutes(-50));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc), Is.True);
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc.AddMinutes(9)), Is.True);
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc.AddMinutes(10)), Is.False, "A full pass is due.");
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc.AddMinutes(-1)), Is.False, "The clock was set back.");
        }

        await test.Watches.EndAsync(MAILBOX.Id);
        Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc), Is.False, "Nobody watches anymore.");

        await test.KeepAsync(comparedUtc: comparedUtc);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc.AddMinutes(16)), Is.True);
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc.AddMinutes(17)), Is.False, "The computer slept.");
        }
    }

    [Test]
    public async Task AComparisonWithoutAChangeIsReported()
    {
        await using var test = new WatchTest(CAPABILITIES, SHORT_WAITS);
        var comparedUtc = DateTimeOffset.UtcNow.AddMinutes(-10);
        await test.KeepAsync(comparedUtc: comparedUtc);
        await ScriptedImapServer.WaitUntilAsync(() => !test.UpToDateReports.IsEmpty, "the watch finds everything unchanged");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.UpToDateReports.First(), Is.GreaterThan(comparedUtc.AddMinutes(9)));
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, comparedUtc.AddMinutes(17)), Is.True);
            Assert.That(test.RequestedRuns, Is.Empty);
        }
    }

    [Test]
    public async Task WithoutABaselineTheConnectionIsOnlyKept()
    {
        await using var test = new WatchTest(CAPABILITIES, SHORT_WAITS);
        var server = await test.KeepAsync(hasBaseline: false);
        test.Inbox.Add("invitation");
        await WaitForIdleAsync(server, 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CountCommands(server, "LIST"), Is.Zero, "Every folder would look changed.");
            Assert.That(test.RequestedRuns, Is.Empty);
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, DateTimeOffset.UtcNow), Is.False);
        }
    }

    [Test]
    public async Task ARunGoesOnWithTheConnection()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);

        var taken = await test.Watches.TakeAsync(MAILBOX, CancellationToken.None);
        await using var connector = taken?.Connector;
        var folders = connector is null ? [] : await connector.GetFoldersAsync(true, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", "Projekte" }));
            Assert.That(server.Commands.Take(4).Select(command => command.Split(' ')[0]), Is.EqualTo(new[] { "EXAMINE", "IDLE", "UNSELECT", "NOOP" }),"The wait ends properly, and then the server has to show that it is still there.");
            Assert.That(CountCommands(server, "AUTHENTICATE"), Is.Zero);
            Assert.That(await test.Watches.TakeAsync(MAILBOX, CancellationToken.None), Is.Null, "It belongs to the run now.");
        }
    }

    [Test]
    public async Task OtherSignInSettingsNeedANewConnection()
    {
        DataSourceMailbox[] otherMailboxes =
        [
            MAILBOX with { Host = "mail.example.org" },
            MAILBOX with { Port = 1993 },
            MAILBOX with { TransportSecurity = MailboxTransportSecurity.STARTTLS },
            MAILBOX with { PasswordEncoding = MailboxPasswordEncoding.FromName("windows-1252") },
            MAILBOX with { Username = "max.mustermann@example.org" },
        ];

        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        foreach (var mailbox in otherMailboxes)
        {
            var server = await test.KeepAsync();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(await test.Watches.TakeAsync(mailbox, CancellationToken.None), Is.Null, mailbox.ToString());
                Assert.That(server.IsClosed, Is.True);
            }
        }

        await test.KeepAsync();
        var taken = await test.Watches.TakeAsync(MAILBOX with { Name = "Another name", MaxMatches = 3 }, CancellationToken.None);
        await using var connector = taken?.Connector;
        Assert.That(connector, Is.Not.Null, "Neither has to do with signing in.");
    }

    [Test]
    public async Task ADeadConnectionIsNotHandedOver([Values] bool ignoresTheEndOfTheWait)
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);
        if (ignoresTheEndOfTheWait)
            server.AnswersDone = false;
        else
            server.Answer("NOOP", "NO Not now");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await test.Watches.TakeAsync(MAILBOX, CancellationToken.None), Is.Null);
            Assert.That(server.IsClosed, Is.True);
            Assert.That(test.LostConnections, Is.Empty, "The run which wanted it signs in right away.");
        }
    }

    /// <remarks>
    /// Some routers end every connection after a few minutes. Each new one means another sign-in.
    /// </remarks>
    [Test]
    public async Task AfterThreeEarlyBreaksTheWatchGivesUp()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        for (var breakNumber = 1; breakNumber <= MailboxWatch.MAX_EARLY_BREAKS; breakNumber++)
        {
            var server = await test.KeepAsync();
            await WaitForIdleAsync(server, 1);
            server.Break();

            var expectedEntries = breakNumber;
            await ScriptedImapServer.WaitUntilAsync(() => CountLogEntries(test, " broke after ") == expectedEntries, "the watch notices that the connection broke");
            if (breakNumber < MailboxWatch.MAX_EARLY_BREAKS)
                await ScriptedImapServer.WaitUntilAsync(() => test.LostConnections.Count == expectedEntries, "the watch asks for a new sign-in");
        }

        await ScriptedImapServer.WaitUntilAsync(() => CountLogEntries(test, "keeps none open anymore") is 1, "the watch gives up");
        var refusedServer = await test.KeepAsync();
        var isRefused = refusedServer.IsClosed;
        test.Watches.ForgetBreaks(MAILBOX.Id);
        var keptServer = await test.KeepAsync();
        await WaitForIdleAsync(keptServer, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.LostConnections, Has.Count.EqualTo(MailboxWatch.MAX_EARLY_BREAKS - 1), "After the last break, the next sync comes at the interval.");
            Assert.That(isRefused, Is.True);
            Assert.That(CountCommands(refusedServer, "IDLE"), Is.Zero);
            Assert.That(keptServer.IsClosed, Is.False);
        }
    }

    [Test]
    public async Task AConnectionWhichLastedBreaksAsOftenAsItWants()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS with { SyncInterval = TimeSpan.FromTicks(1) });
        for (var breakNumber = 1; breakNumber <= 2 * MailboxWatch.MAX_EARLY_BREAKS; breakNumber++)
        {
            var server = await test.KeepAsync();
            await WaitForIdleAsync(server, 1);
            server.Break();

            var expectedBreaks = breakNumber;
            await ScriptedImapServer.WaitUntilAsync(() => test.LostConnections.Count == expectedBreaks, "the watch asks for a new sign-in");
        }
    }

    [Test]
    public async Task AServerTheOrganizationForbidsLosesItsConnection()
    {
        await using var test = new WatchTest(CAPABILITIES, SHORT_WAITS);
        var server = await test.KeepAsync();
        test.IsServerAllowed = false;

        await ScriptedImapServer.WaitUntilAsync(() => server.IsClosed, "the watch closes the connection");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.LostConnections, Is.Empty, "Nobody shall sign in again.");
            Assert.That(CountLogEntries(test, "no longer allows"), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task AMailboxNobodyTracksKeepsNoConnection()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        var watchedServer = await test.KeepAsync();
        await WaitForIdleAsync(watchedServer, 1);

        // Every run which is asked for tracks the mailboxes anew:
        test.Track(MAILBOX.Id);
        var isStillWatched = watchedServer.IsIdle;
        test.Track();
        await ScriptedImapServer.WaitUntilAsync(() => watchedServer.IsClosed, "the watch closes the connection");
        var pausedServer = await test.KeepAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isStillWatched, Is.True);
            Assert.That(CountCommands(watchedServer, "LOGOUT"), Is.EqualTo(1), "The server hears that nobody needs the connection anymore.");
            Assert.That(pausedServer.IsClosed, Is.True, "The user paused the updates while the run was still going on.");
            Assert.That(test.LostConnections, Is.Empty);
        }
    }

    [Test]
    public async Task ARunWhichCannotBeQueuedIsLeftToTheNextSync()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        test.QueueFailure = new InvalidOperationException("The queue is closed.");
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);
        test.Inbox.Add("invitation");
        server.Announce("* 3 EXISTS");

        await WaitForIdleAsync(server, 2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(test.Log.Entries.Count(entry => entry.Level is LogLevel.Warning), Is.EqualTo(1));
            Assert.That(test.Watches.IsUpToDate(MAILBOX.Id, DateTimeOffset.UtcNow), Is.False);
        }
    }

    /// <remarks>
    /// A mailing list may bring a mail every few seconds.
    /// </remarks>
    [Test]
    public async Task AnnouncementsAreLookedIntoAtADistance()
    {
        var distance = TimeSpan.FromMilliseconds(1500);
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS with { AnnouncementDistance = distance });
        var server = await test.KeepAsync();
        await WaitForIdleAsync(server, 1);

        var stopwatch = Stopwatch.StartNew();
        server.Announce(@"* 1 FETCH (FLAGS (\Seen))");
        await WaitForIdleAsync(server, 2);
        server.Announce(@"* 1 FETCH (FLAGS (\Seen))");
        await WaitForIdleAsync(server, 3);

        // The clock of the system and the stopwatch need not agree to the millisecond:
        Assert.That(stopwatch.Elapsed, Is.GreaterThan(distance - TimeSpan.FromMilliseconds(100)));
    }

    [Test]
    public async Task TheLogSaysOnceHowAMailboxIsWatched()
    {
        await using var test = new WatchTest(CAPABILITIES, LONG_WAITS);
        await test.KeepAgainAsync();
        await test.KeepAgainAsync();
        await test.KeepAgainAsync(hasBaseline: false, hasMoreToDo: true);
        await test.KeepAgainAsync();
        await test.KeepAgainAsync(hasBaseline: false);
        await test.KeepAgainAsync();

        await using var testWithoutIdle = new WatchTest(CAPABILITIES.Replace(" IDLE", string.Empty, StringComparison.Ordinal), LONG_WAITS);
        await testWithoutIdle.KeepAgainAsync();

        var entries = test.Log.Entries.Where(entry => entry.Level is LogLevel.Information).Select(entry => entry.Message).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries, Has.Count.EqualTo(3), "One line per change, not one per run.");
            Assert.That(entries[0], Does.Contain("announces changes in the inbox"));
            Assert.That(entries[1], Does.Contain("left something undone").And.Contain("every 16 minutes only"));
            Assert.That(entries[2], Is.EqualTo(entries[0]));
            Assert.That(CountLogEntries(testWithoutIdle, "announces no changes"), Is.EqualTo(1));
            Assert.That(entries, Has.None.Contains(MAILBOX.Host).Or.None.Contains(MAILBOX.Username));
        }
    }

    private static int CountCommands(ScriptedImapServer server, string commandStart) => server.Commands.Count(command => command.StartsWith(commandStart, StringComparison.Ordinal));

    private static int CountLogEntries(WatchTest test, string text) => test.Log.Entries.Count(entry => entry.Message.Contains(text, StringComparison.Ordinal));

    private static Task WaitForIdleAsync(ScriptedImapServer server, int waitNumber) => ScriptedImapServer.WaitUntilAsync(() => server.IsIdle && CountCommands(server, "IDLE") >= waitNumber, $"the watch waits for the {waitNumber}. time");

    /// <summary>
    /// A mailbox with two folders and three mails, and the watch on it. What the watch asks for and tells is only noted down.
    /// </summary>
    private sealed class WatchTest : IAsyncDisposable
    {
        private readonly MailboxWatchCallbacks callbacks;

        public WatchTest(string capabilities, MailboxWatchTimings timings)
        {
            this.Mailbox = new ScriptedMailbox(capabilities);
            this.Inbox = this.Mailbox.AddFolder("INBOX");
            this.Inbox.Add("offer");
            this.Inbox.Add("report");
            this.Projects = this.Mailbox.AddFolder("Projekte");
            this.Projects.Add("schedule");

            this.callbacks = new(_ => this.IsServerAllowed, this.RequestRunAsync, (_, comparedUtc) => this.UpToDateReports.Enqueue(comparedUtc), this.LostConnections.Enqueue);
            this.Watches = new MailboxWatches(timings, this.Log);
            this.Track(MAILBOX.Id);
        }

        public ScriptedMailbox Mailbox { get; }

        public ScriptedMailFolder Inbox { get; }

        public ScriptedMailFolder Projects { get; }

        public MailboxWatches Watches { get; }

        public LogRecorder Log { get; } = new();

        public ConcurrentQueue<DataSourceEmbeddingRefreshMode> RequestedRuns { get; } = [];

        public ConcurrentQueue<DateTimeOffset> UpToDateReports { get; } = [];

        public ConcurrentQueue<string> LostConnections { get; } = [];

        public bool IsServerAllowed { get; set; } = true;

        /// <summary>
        /// What goes wrong when the watch asks for a run, or null.
        /// </summary>
        public Exception? QueueFailure { get; set; }

        public void Track(params string[] mailboxIds) => this.Watches.Track(mailboxIds, this.callbacks);

        /// <summary>
        /// Hands over a new connection to the watch, as a run does which found the mailbox as it stands now.
        /// </summary>
        /// <param name="hasBaseline">Whether the run got through everything.</param>
        /// <param name="hasMoreToDo">Whether the run was one step of several.</param>
        /// <param name="comparedUtc">When the run asked how the folders stand. Null for right now.</param>
        /// <param name="lastFullPassUtc">When the last full pass was. Null for right now.</param>
        /// <returns>The server at the other end, without the commands of the run.</returns>
        public async Task<ScriptedImapServer> KeepAsync(bool hasBaseline = true, bool hasMoreToDo = false, DateTimeOffset? comparedUtc = null, DateTimeOffset? lastFullPassUtc = null)
        {
            var server = this.Mailbox.CreateServer();
            var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(new LogRecorder()), await server.ConnectAsync()) { AnswerLimit = TimeSpan.FromMilliseconds(500) };
            await connector.ConnectAsync(MAILBOX, "correct horse battery staple", MailServerPolicy.ANY_SERVER, CancellationToken.None);

            var nowUtc = DateTimeOffset.UtcNow;
            Dictionary<string, MailFolderBaseline> folders = new(StringComparer.Ordinal);
            foreach (var folder in await connector.GetFoldersAsync(false, CancellationToken.None))
                if (await connector.GetFolderStateAsync(folder.FullName, CancellationToken.None) is { } state)
                    folders.Add(folder.FullName, new(state, (int)state.MessageCount));

            server.ForgetCommands();
            var baseline = new MailboxBaseline(MailboxBaselineScope.Of(MAILBOX, MailAccount.Of(MAILBOX, []), "SIGNATURE"), lastFullPassUtc ?? nowUtc, folders);
            await this.Watches.KeepAsync(connector, new WatchedMailbox(MAILBOX, "INBOX", hasBaseline ? baseline : null, comparedUtc ?? nowUtc, hasMoreToDo));
            return server;
        }

        /// <summary>
        /// Hands over a new connection instead of the last one.
        /// </summary>
        public async Task KeepAgainAsync(bool hasBaseline = true, bool hasMoreToDo = false)
        {
            await this.Watches.EndAsync(MAILBOX.Id);
            await this.KeepAsync(hasBaseline, hasMoreToDo);
        }

        public async ValueTask DisposeAsync()
        {
            await this.Watches.EndAsync(MAILBOX.Id);
            this.Watches.StopAll();
        }

        private Task RequestRunAsync(string mailboxId, DataSourceEmbeddingRefreshMode refreshMode)
        {
            if (this.QueueFailure is { } failure)
                throw failure;

            this.RequestedRuns.Enqueue(refreshMode);
            return Task.CompletedTask;
        }
    }
}