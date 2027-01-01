using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how List Mail Folders finds a folder by its name, and that every folder of a large mailbox can be reached.
/// </summary>
/// <remarks>
/// A user says "into the folder Travel", while the mail tools need its full path. Some mailboxes have several hundred
/// folders, so a list which ends after some of them hides just the one the user means.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ListMailFoldersToolTests : ToolRegistryTestBase
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private static readonly DataSourceMailbox WORK = new() { Num = 1, Id = "7d3a1e9c-5b2f-4c8e-a4d6-0e9b1f7c2a83", Name = "Work", ConfidenceLevel = ConfidenceLevel.MEDIUM };
    private static readonly DataSourceMailbox PRIVATE = new() { Num = 2, Id = "2f6c8a1d-9e3b-4d7a-b5c2-8a1e0f6d3b94", Name = "Private", ConfidenceLevel = ConfidenceLevel.HIGH };

    private static readonly DateTimeOffset SYNCED_AT = new(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<MailFolderRecord> FOLDERS =
    [
        Folder("Drafts", MailFolderSpecialUse.DRAFTS),
        Folder("INBOX"),
        Folder("INBOX/Travel"),
        Folder("Projekte/2025/Rechnungen"),
        Folder("Projekte/2026/Rechnungen"),
        Folder("Projekte/2026/Verträge"),
        Folder("Übersicht 日本"),
    ];

    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private PromptInjectionGuardService guardService = null!;

    [SetUp]
    public void PrepareRuntime()
    {
        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.guardService = new PromptInjectionGuardService(this.rustService, new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
    }

    [TearDown]
    public void StopRuntime()
    {
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [TestCase("travel", new[] { "INBOX/Travel" })]
    [TestCase("TRAVEL", new[] { "INBOX/Travel" })]
    [TestCase("rechnungen 2026", new[] { "Projekte/2026/Rechnungen" })]
    [TestCase("  Rechnungen   Projekte ", new[] { "Projekte/2025/Rechnungen", "Projekte/2026/Rechnungen" })]
    [TestCase("Projekte/2026", new[] { "Projekte/2026/Rechnungen", "Projekte/2026/Verträge" })]
    [TestCase(@"Projekte\Rechnungen", new[] { "Projekte/2025/Rechnungen", "Projekte/2026/Rechnungen" }, Description = "The model wrote another hierarchy delimiter than the server.")]
    [TestCase("VERTRÄGE", new[] { "Projekte/2026/Verträge" })]
    [TestCase("übersicht 日本", new[] { "Übersicht 日本" })]
    [TestCase("rechnungen 2027", new string[0])]
    public void AFolderIsFoundByTheWordsOfItsPath(string name, string[] expected)
    {
        var page = Select(FOLDERS, $$"""{"name":{{JsonSerializer.Serialize(name)}}}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.Folders.Select(folder => folder.Path), Is.EqualTo(expected));
            Assert.That(page.MatchCount, Is.EqualTo(expected.Length));
            Assert.That(page.HasMore, Is.False);
        }
    }

    [Test]
    public void WithoutANameEveryFolderIsListed() => Assert.That(Select(FOLDERS, "{}").Folders, Is.EqualTo(FOLDERS));

    /// <remarks>
    /// The folder the user means comes last here, where a list which ends early never gets.
    /// </remarks>
    [Test]
    public void TheLastOfManyFoldersIsFoundByItsNameAndReachedByPages()
    {
        List<MailFolderRecord> folders = [..Enumerable.Range(1, 349).Select(number => Folder($"INBOX/Project {number:000}")), Folder("Older/Travel")];

        var found = Select(folders, """{"name":"travel"}""");
        var pages = Enumerable.Range(1, 4).Select(page => Select(folders, $$"""{"page":{{page}}}""")).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Folders.Single().Path, Is.EqualTo("Older/Travel"));
            Assert.That(pages.SelectMany(page => page.Folders), Is.EqualTo(folders), "A folder is missing, or listed twice.");
            Assert.That(pages.Select(page => page.Folders.Count), Is.EqualTo(new[] { 100, 100, 100, 50 }));
            Assert.That(pages.Select(page => page.HasMore), Is.EqualTo(new[] { true, true, true, false }));
            Assert.That(pages.Select(page => page.MatchCount), Is.All.EqualTo(350));
            Assert.That(Refusal(() => Select(folders, """{"page":5}""")), Does.Contain("must be at most 4 for the 350 folders which match, but was 5"));
        }
    }

    [Test]
    public void AFullLastPageHasNoneAfterIt()
    {
        var folders = Enumerable.Range(1, ListMailFoldersTool.FOLDERS_PER_PAGE).Select(number => Folder($"Project {number:000}")).ToList();

        Assert.That(Select(folders, "{}").HasMore, Is.False);
    }

    [TestCase("""{"name":""}""", "'name' must not be empty")]
    [TestCase("""{"name":" / "}""", "'name' must contain at least one word. Leave it out to list all folders.")]
    [TestCase("""{"name":"travel\nplans"}""", "'name'")]
    [TestCase("""{"page":0}""", "'page'")]
    [TestCase("""{"page":2}""", "'page' may be above 1 only for exactly one mailbox in 'mailbox_ids', but was 2 for 2.")]
    [TestCase("""{"mailbox_ids":["11111111-1111-1111-1111-111111111111"]}""", "'mailbox_ids'")]
    public void WrongArgumentsAreRefused(string json, string expected) =>
        Assert.That(Refusal(() => ListMailFoldersTool.ReadRequest(Arguments(json), [WORK, PRIVATE])), Does.Contain(expected));

    [Test]
    public async Task AFolderTellsItsPathAndWhatItHoldsOnTheServer()
    {
        IReadOnlyList<MailFolderRecord> folders = [Folder("Archive", messageCount: 900, unseenCount: 3), Folder("Empty", messageCount: 0, unseenCount: 0), Folder("Sent Items", MailFolderSpecialUse.SENT), Folder("New", messageCount: null, unseenCount: null)];

        var description = await this.DescribeAsync(WORK, Coverage(folders), "{}");

        Assert.That(description["folders"]!.ToJsonString(), Is.EqualTo(JsonNode.Parse("""
            [
              {"path":"Archive","server_message_count":900,"server_unseen_count":3},
              {"path":"Empty","server_message_count":0,"server_unseen_count":0},
              {"path":"Sent Items","server_message_count":12,"server_unseen_count":1,"special_folder":"sent"},
              {"path":"New"}
            ]
            """)!.ToJsonString()), "A folder the server did not tell about yet is not an empty one.");
    }

    /// <remarks>
    /// In a mailbox which several people share, others name the folders.
    /// </remarks>
    [Test]
    public async Task ThePathsGoThroughTheFilterAsNames()
    {
        var description = await this.DescribeAsync(WORK, Coverage([Folder("INBOX"), Folder($"INBOX/{SUSPICIOUS_PASSAGE}")]), "{}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "names" }));
            Assert.That(PathsOf(description), Is.EqualTo(new[] { "INBOX", $"INBOX/{FakeRuntime.REDACTION_MARKER}" }));
        }
    }

    [TestCase("", false)]
    [TestCase("Projekte", true)]
    public async Task WhenNothingMatchesTheResultSaysWhereTheFolderMayLie(string rootFolder, bool namesTheRootFolder)
    {
        var description = await this.DescribeAsync(WORK with { RootFolder = rootFolder }, Coverage(FOLDERS), """{"name":"holidays"}""");
        var issue = description["issues"]!.AsArray().Single()!.GetValue<string>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PathsOf(description), Is.Empty);
            Assert.That(description["matching_folder_count"]!.GetValue<int>(), Is.Zero);
            Assert.That(issue, Does.Contain("AI Studio leaves out the trash, the junk folder, and the folder for deleted mails, together with the folders inside them"));
            Assert.That(issue.Contains("limited this mailbox to one folder", StringComparison.Ordinal), Is.EqualTo(namesTheRootFolder));
        }
    }

    [Test]
    public async Task WhatKeepsAIStudioFromKnowingNewFoldersIsAnIssue()
    {
        var firstSync = await this.DescribeAsync(WORK, new(null, null, null, null, null, FOLDERS), "{}");
        var refusedAndPaused = await this.DescribeAsync(WORK, new(null, SYNCED_AT, SYNCED_AT.AddHours(1), SYNCED_AT.AddHours(2), null, FOLDERS), "{}");
        var unreadable = await this.DescribeAsync(WORK, null, "{}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(IssuesOf(firstSync), Is.EqualTo(new[] { "The first sync of this mailbox is still running, so some of its folders may be missing." }));
            Assert.That(firstSync.ContainsKey("last_complete_sync"), Is.False);
            Assert.That(IssuesOf(refusedAndPaused), Has.Count.EqualTo(2).And.Some.Contains("refused to let AI Studio sign in at 2026-12-31T09:00+00:00").And.Some.Contains("paused the updates of this mailbox at 2026-12-31T10:00+00:00"));
            Assert.That(refusedAndPaused["last_complete_sync"]!.GetValue<string>(), Is.EqualTo("2026-12-31T08:00+00:00"));
            Assert.That(IssuesOf(unreadable), Is.EqualTo(new[] { "The folders of this mailbox could not be listed right now, so they are missing rather than not found." }));
            Assert.That(unreadable.ContainsKey("folders"), Is.False);
        }
    }

    /// <remarks>
    /// Users often create a folder and ask right away to move mails there.
    /// </remarks>
    [Test]
    public async Task ANewFolderMayBeMissingUntilTheRequestedSyncIsDone()
    {
        var description = await this.DescribeAsync(WORK, Coverage([Folder("INBOX")]), "{}", MailSyncDecision.SYNC_REQUESTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description["sync_requested"]!.GetValue<bool>(), Is.True);
            Assert.That(IssuesOf(description).Single(), Does.StartWith("Folders created, renamed, or moved since the last complete sync").And.Contain("AI Studio started a sync").And.EndWith("tell the user to ask again shortly."));
        }
    }

    [Test]
    public void TheFunctionOffersExactlyTheMailboxesGiven()
    {
        var function = ListMailFoldersTool.DescribeMailboxes(this.Tool().GetDefinition().Function, [WORK, PRIVATE]);
        var properties = JsonNode.Parse(function.Parameters.GetRawText())!["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.DescriptionForLLM, Does.Contain($"- id={WORK.Id}, name='Work'").And.Contain($"- id={PRIVATE.Id}, name='Private'"));
            Assert.That(properties[MailToolArguments.MAILBOX_IDS_ARGUMENT]!["items"]!["enum"]!.AsArray().Select(id => id!.GetValue<string>()), Is.EqualTo(new[] { WORK.Id, PRIVATE.Id }));
        }
    }

    [Test]
    public void TheToolKeepsToTheRulesOfAMailbox()
    {
        var tool = this.Tool();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tool.IsAvailable, Is.False, "Without the previews, the tool does not exist.");
            Assert.That(tool.OutboundData, Is.EqualTo(ToolOutboundData.NONE), "The index knows the folders.");
            Assert.That(tool.ResultFiltering, Is.EqualTo(ToolResultFiltering.BY_TOOL), "The names of folders were written by others.");
        }
    }

    // Stating its definition needs none of the services the tool lists the folders with:
    private ListMailFoldersTool Tool() => new(this.SettingsManager, new MailboxRetrievalService(this.SettingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance), null!, null!, NullLogger<ListMailFoldersTool>.Instance);

    private async Task<JsonObject> DescribeAsync(DataSourceMailbox mailbox, MailboxCoverage? coverage, string json, MailSyncDecision sync = MailSyncDecision.NOT_NEEDED) =>
        (await ListMailFoldersTool.DescribeAsync([new(mailbox, coverage, coverage is null ? MailFolderPage.EMPTY : Select(coverage.Folders, json), sync)], this.guardService, null, TimeZoneInfo.Utc)).Single()!.AsObject();

    private static MailFolderPage Select(IReadOnlyList<MailFolderRecord> folders, string json)
    {
        var request = ListMailFoldersTool.ReadRequest(Arguments(json), [WORK]);
        return ListMailFoldersTool.SelectFolders(folders, request.Words, request.Page);
    }

    private static IReadOnlyList<string> PathsOf(JsonObject description) => description["folders"]!.AsArray().Select(folder => folder!["path"]!.GetValue<string>()).ToList();

    private static IReadOnlyList<string> IssuesOf(JsonObject description) => description["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()).ToList();

    private static MailboxCoverage Coverage(IReadOnlyList<MailFolderRecord> folders) => new(null, SYNCED_AT, null, null, null, folders);

    private static MailFolderRecord Folder(string path, MailFolderSpecialUse specialUse = MailFolderSpecialUse.NONE, long? messageCount = 12, long? unseenCount = 1) => new(path, specialUse, 1, 100, null, messageCount, unseenCount, null);

    private static JsonElement Arguments(string json) => JsonSerializer.Deserialize<JsonElement>(json);

    private static string Refusal(Action read) => Assert.Throws<ArgumentException>(read)!.Message;
}