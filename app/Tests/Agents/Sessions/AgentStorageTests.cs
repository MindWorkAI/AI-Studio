using System.Text;

using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.FileSearch;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Agents.Sessions;

/// <summary>
/// Checks how the agent team stores its sessions.
/// </summary>
[TestFixture]
public sealed class AgentStorageTests
{
    private string dataDirectory = string.Empty;

    private AgentStorage storage = null!;

    [SetUp]
    public void CreateStorage()
    {
        this.dataDirectory = Path.Join(Path.GetTempPath(), $"ai-studio-agents-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.dataDirectory);
        this.storage = this.OpenStorage();
    }

    [TearDown]
    public void DeleteDataDirectory() => Directory.Delete(this.dataDirectory, recursive: true);

    private AgentStorage OpenStorage() => new(NullLogger<AgentStorage>.Instance, new() { DataDirectory = this.dataDirectory });

    private string SessionFile(AgentSession session) => Path.Join(this.storage.GetSessionDirectory(session.Key), "session.json");

    private string EventsFile(AgentSession session) => Path.Join(this.storage.GetSessionDirectory(session.Key), "events.jsonl");

    private async Task<AgentSession> CreateSessionAsync(string name = "A task")
    {
        var session = new AgentSession { Name = name, Task = "Do something." };
        await this.storage.CreateSessionAsync(session);
        return session;
    }

    private async Task<List<AgentSessionLoadResult>> ListAsync(AgentStorage openedStorage)
    {
        List<AgentSessionLoadResult> results = [];
        await foreach (var result in openedStorage.ListSessionsAsync(AgentWorkspace.DEFAULT_WORKSPACE_ID))
            results.Add(result);

        return results;
    }

    private async Task<List<AgentSessionEvent>> ReadEventsAsync(AgentSession session)
    {
        List<AgentSessionEvent> events = [];
        await foreach (var sessionEvent in this.storage.ReadEventsAsync(session.Key))
            events.Add(sessionEvent);

        return events;
    }

    [Test]
    public async Task LookingForSessionsCreatesNoFolder()
    {
        Assert.That(await this.ListAsync(this.storage), Is.Empty);
        Assert.That(Directory.EnumerateFileSystemEntries(this.dataDirectory), Is.Empty);
    }

    [Test]
    public async Task ASessionSurvivesTheEndOfTheApp()
    {
        var session = await this.CreateSessionAsync("Messe in Köln 日本");
        session.Status = AgentSessionStatus.RUNNING;
        session.Plan = new() { Goal = "A goal", Steps = [new() { Id = 1, Title = "A step" }] };
        await this.storage.StoreSessionAsync(session);

        var listed = (await this.ListAsync(this.OpenStorage())).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(listed.Status, Is.EqualTo(AgentSessionLoadStatus.LOADED));
            Assert.That(listed.Key, Is.EqualTo(session.Key));
            Assert.That(listed.Session!.Key, Is.EqualTo(session.Key));
            Assert.That(listed.Session.Name, Is.EqualTo("Messe in Köln 日本"));
            Assert.That(listed.Session.Status, Is.EqualTo(AgentSessionStatus.RUNNING));
            Assert.That(listed.Session.Plan!.Steps.Single().Title, Is.EqualTo("A step"));
            Assert.That(listed.Session.CreatedAt, Is.EqualTo(session.CreatedAt));
            Assert.That(listed.Session.UpdatedAt, Is.GreaterThanOrEqualTo(session.CreatedAt));
            Assert.That(File.Exists(Path.Join(this.dataDirectory, "agentWorkspaces", AgentWorkspace.DEFAULT_WORKSPACE_ID.ToString(), "workspace.json")), Is.True);
        }
    }

    [Test]
    public async Task ANewSessionNeverReplacesAnotherOne()
    {
        var session = await this.CreateSessionAsync();
        Assert.That(async () => await this.storage.CreateSessionAsync(new() { Key = session.Key }), Throws.InstanceOf<IOException>());
    }

    [Test]
    public async Task ADeletedSessionDoesNotComeBack()
    {
        var session = await this.CreateSessionAsync();
        await this.storage.AppendEventAsync(session, new() { Kind = AgentSessionEventKind.RUN_STARTED });
        await this.storage.StoreReportAsync(session, 1, "A report");
        await this.storage.DeleteSessionAsync(session.Key);
        await this.storage.DeleteSessionAsync(session.Key);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Directory.Exists(this.storage.GetSessionDirectory(session.Key)), Is.False);
            Assert.That(async () => await this.storage.StoreSessionAsync(session), Throws.InstanceOf<DirectoryNotFoundException>());
            Assert.That(async () => await this.storage.AppendEventAsync(session, new()), Throws.InstanceOf<DirectoryNotFoundException>());
            Assert.That(async () => await this.storage.StoreReportAsync(session, 1, "A report"), Throws.InstanceOf<DirectoryNotFoundException>());
            Assert.That((await this.storage.LoadSessionAsync(session.Key)).Status, Is.EqualTo(AgentSessionLoadStatus.NOT_FOUND));
            Assert.That(await this.ListAsync(this.storage), Is.Empty);
            Assert.That(Directory.Exists(this.storage.GetSessionDirectory(session.Key)), Is.False);
        }
    }

    /// <summary>
    /// An older version loses what it does not know, so it must not write into a session of a newer one at all.
    /// </summary>
    [Test]
    public async Task ASessionOfANewerVersionIsShownAndDeletedButNeverChanged()
    {
        var session = await this.CreateSessionAsync();
        var json = (await File.ReadAllTextAsync(this.SessionFile(session)))
            .Replace("\"format_version\": 1", "\"format_version\": 2, \"new_property\": { \"level\": 3 }")
            .Replace("\"CREATED\"", "\"SCHEDULED\"");
        await File.WriteAllTextAsync(this.SessionFile(session), json);

        var loaded = (await this.storage.LoadSessionAsync(session.Key)).Session!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.IsReadOnly, Is.True);
            Assert.That(loaded.Name, Is.EqualTo("A task"));
            Assert.That(loaded.Status, Is.EqualTo(AgentSessionStatus.INTERRUPTED));
            Assert.That(async () => await this.storage.StoreSessionAsync(loaded), Throws.InvalidOperationException);
            Assert.That(async () => await this.storage.AppendEventAsync(loaded, new()), Throws.InvalidOperationException);
            Assert.That(async () => await this.storage.StoreEpisodeAsync(loaded, 1, 1, new()), Throws.InvalidOperationException);
            Assert.That(async () => await this.storage.StoreReportAsync(loaded, 1, "A report"), Throws.InvalidOperationException);
            Assert.That(async () => await this.storage.StoreResultAsync(loaded, "A result"), Throws.InvalidOperationException);
            Assert.That(await File.ReadAllTextAsync(this.SessionFile(session)), Is.EqualTo(json));
        }

        await this.storage.DeleteSessionAsync(session.Key);
        Assert.That(Directory.Exists(this.storage.GetSessionDirectory(session.Key)), Is.False);
    }

    [TestCase("""{ "format_version": 2, "name": { "text": "A task" } }""", AgentSessionLoadStatus.NEEDS_NEWER_VERSION)]
    [TestCase("""{ "format_version": 1, "name": { "text": "A task" } }""", AgentSessionLoadStatus.UNREADABLE)]
    [TestCase("{ \"format_version\": 2, \"name\"", AgentSessionLoadStatus.UNREADABLE)]
    [TestCase("null", AgentSessionLoadStatus.UNREADABLE)]
    [TestCase("", AgentSessionLoadStatus.UNREADABLE)]
    public async Task ASessionWhichCannotBeReadIsListedWithTheReason(string json, AgentSessionLoadStatus expectedStatus)
    {
        var session = await this.CreateSessionAsync();
        await File.WriteAllTextAsync(this.SessionFile(session), json);

        var listed = (await this.ListAsync(this.storage)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(listed.Status, Is.EqualTo(expectedStatus));
            Assert.That(listed.Key, Is.EqualTo(session.Key));
            Assert.That(listed.Session, Is.Null);
        }
    }

    [Test]
    public async Task AFolderWithoutItsSessionIsListedSoThatTheUserCanDeleteIt()
    {
        var session = await this.CreateSessionAsync();
        File.Delete(this.SessionFile(session));
        Directory.CreateDirectory(Path.Join(this.dataDirectory, "agentWorkspaces", AgentWorkspace.DEFAULT_WORKSPACE_ID.ToString(), "no session"));

        Assert.That((await this.ListAsync(this.storage)).Single(), Is.EqualTo(new AgentSessionLoadResult(session.Key, AgentSessionLoadStatus.NOT_FOUND)));
    }

    /// <summary>
    /// The team only reads the folders of the user, whatever somebody wrote into the file or the code set.
    /// </summary>
    [Test]
    public async Task TheFoldersOfTheUserAreNeverWritable()
    {
        var session = await this.CreateSessionAsync();
        session.Folders = [new() { Path = "/samples", Access = ChatFolderAccess.READ_AND_WRITE }];
        await this.storage.StoreSessionAsync(session);
        var json = await File.ReadAllTextAsync(this.SessionFile(session));
        await File.WriteAllTextAsync(this.SessionFile(session), json.Replace("\"access\": \"READ\"", "\"access\": \"READ_AND_WRITE\""));

        var loaded = (await this.storage.LoadSessionAsync(session.Key)).Session!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json, Does.Not.Contain("READ_AND_WRITE"));
            Assert.That(await File.ReadAllTextAsync(this.SessionFile(session)), Does.Contain("READ_AND_WRITE"), "The test did not change the file.");
            Assert.That(loaded.Folders.Single().Access, Is.EqualTo(ChatFolderAccess.READ));
        }
    }

    [Test]
    public async Task EventsStayInTheirOrder()
    {
        var session = await this.CreateSessionAsync();
        await Task.WhenAll(Enumerable.Range(1, 50).Select(number => this.storage.AppendEventAsync(session, new() { Kind = AgentSessionEventKind.TOOL_CALL, RunId = number, Detail = "line\nbreak ä 日本" })));

        var events = await this.ReadEventsAsync(session);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(events.Select(sessionEvent => sessionEvent.RunId!.Value), Is.EquivalentTo(Enumerable.Range(1, 50)));
            Assert.That(events.Select(sessionEvent => sessionEvent.Detail), Is.All.EqualTo("line\nbreak ä 日本"));
            Assert.That(await File.ReadAllLinesAsync(this.EventsFile(session)), Has.Length.EqualTo(50));
        }
    }

    [Test]
    public async Task ASessionWithoutEventsHasNone()
    {
        var session = await this.CreateSessionAsync();
        Assert.That(await this.ReadEventsAsync(session), Is.Empty);
    }

    /// <summary>
    /// A crash leaves half a line behind, possibly in the middle of a character.
    /// </summary>
    [Test]
    public async Task HalfALineCostsNoOtherEvent()
    {
        var session = await this.CreateSessionAsync();
        await this.storage.AppendEventAsync(session, new() { Kind = AgentSessionEventKind.RUN_STARTED, RunId = 1 });
        await File.AppendAllBytesAsync(this.EventsFile(session), [..Encoding.UTF8.GetBytes("""{"time":"2027-01-01T08:00:00+00:00","kind":"RUN_ENDED","detail":"K"""), 0xC3]);

        var eventsAfterTheCrash = await this.ReadEventsAsync(session);
        await this.storage.AppendEventAsync(session, new() { Kind = AgentSessionEventKind.RUN_STARTED, RunId = 2 });
        await this.storage.AppendEventAsync(session, new() { Kind = AgentSessionEventKind.RUN_STARTED, RunId = 3 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(eventsAfterTheCrash.Select(sessionEvent => sessionEvent.RunId), Is.EqualTo(new int?[] { 1 }));
            Assert.That((await this.ReadEventsAsync(session)).Select(sessionEvent => sessionEvent.RunId), Is.EqualTo(new int?[] { 1, 2, 3 }));
        }
    }

    /// <summary>
    /// A backup copies the files while the team works.
    /// </summary>
    [Test]
    public async Task EventsAreAddedWhileSomebodyReadsTheFile()
    {
        var session = await this.CreateSessionAsync();
        await this.storage.AppendEventAsync(session, new() { Kind = AgentSessionEventKind.RUN_STARTED });
        await using var backup = new FileStream(this.EventsFile(session), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        await this.storage.AppendEventAsync(session, new() { Kind = AgentSessionEventKind.RUN_ENDED });
        Assert.That(await this.ReadEventsAsync(session), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task TheChatOfARunIsStoredLikeEveryOtherChat()
    {
        var session = await this.CreateSessionAsync();
        var chat = new ChatThread { Name = "Research", RequiredProviderConfidence = ConfidenceLevel.MEDIUM };
        await this.storage.StoreEpisodeAsync(session, 2, 1, new() { Name = "Too early" });
        await this.storage.StoreEpisodeAsync(session, 2, 1, chat);

        var loaded = await this.storage.TryLoadEpisodeAsync(session.Key, 2, 1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(Path.Join(this.storage.GetSessionDirectory(session.Key), "runs", "2", "episode-01.json")), Is.True);
            Assert.That(loaded!.Name, Is.EqualTo("Research"));
            Assert.That(loaded.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(await this.storage.TryLoadEpisodeAsync(session.Key, 2, 2), Is.Null);
            Assert.That(await this.storage.TryLoadEpisodeAsync(session.Key, 3, 1), Is.Null);
            Assert.That(async () => await this.storage.StoreEpisodeAsync(session, 0, 1, chat), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(async () => await this.storage.StoreEpisodeAsync(session, 1, 0, chat), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }
    }

    [Test]
    public async Task ReportsAndTheResultAreMarkdownFiles()
    {
        var session = await this.CreateSessionAsync();
        await this.storage.StoreReportAsync(session, 1, "# Köln\n\n日本");
        await this.storage.StoreResultAsync(session, "# Ergebnis");

        var directory = this.storage.GetSessionDirectory(session.Key);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.storage.TryReadReportAsync(session.Key, 1), Is.EqualTo("# Köln\n\n日本"));
            Assert.That(await this.storage.TryReadReportAsync(session.Key, 2), Is.Null);
            Assert.That(await this.storage.TryReadResultAsync(session.Key), Is.EqualTo("# Ergebnis"));
            Assert.That(await File.ReadAllBytesAsync(Path.Join(directory, "runs", "1", "report.md")), Is.EqualTo("# Köln\n\n日本"u8.ToArray()));
            Assert.That(File.Exists(Path.Join(directory, "result.md")), Is.True);
        }
    }

    [Test]
    public async Task ACrashLeavesNoTemporaryFilesBehind()
    {
        var session = await this.CreateSessionAsync();
        var temporaryFile = $"{this.SessionFile(session)}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllTextAsync(temporaryFile, "{");

        await this.ListAsync(this.OpenStorage());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(temporaryFile), Is.False);
            Assert.That(File.Exists(this.SessionFile(session)), Is.True);
        }
    }
}