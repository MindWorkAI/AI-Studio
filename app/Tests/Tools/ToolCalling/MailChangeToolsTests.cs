using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Mail;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks Mark Mails, Move Mails, and Delete Mails from the confirmation to the undo, at a scripted mail server.
/// </summary>
/// <remarks>
/// The user agrees to what the confirmation shows. So nothing else may change afterward, whatever arrives in between,
/// and the user can take back what did.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class MailChangeToolsTests : ToolRegistryTestBase
{
    private const string UNREAD_TO_PROJECTS = """{"is_unread":true,"folder":"INBOX","target_folder":"Projekte"}""";
    private const string UNREAD = """{"is_unread":true}""";

    private readonly List<ToolProgress> progress = [];

    private ToolLog log = null!;

    [SetUp]
    public void ForgetEarlierCalls()
    {
        this.progress.Clear();
        this.log = new();
    }

    [Test]
    public async Task OnlyTheConfirmedMailsMoveAndTheUserCanTakeThemBack()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 3);
        var inboxBefore = mailbox.Sync.Inbox.Mails.Select(mail => mail.Name).Order(StringComparer.Ordinal).ToList();
        var tool = this.CreateMoveTool(mailbox);

        var confirmation = await tool.DescribeCallAsync(Arguments(UNREAD_TO_PROJECTS), this.DescriptionContext(mailbox));
        mailbox.Sync.Inbox.Add("late 1", string.Empty);
        mailbox.Sync.Inbox.Add("late 2", string.Empty);
        await mailbox.SyncAsync();

        var result = await tool.ExecuteAsync(Arguments(UNREAD_TO_PROJECTS), this.RunContext(mailbox, tool, confirmation));
        var content = result.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(confirmation), Does.Contain("into the folder '[Projekte]'").And.Contain("Number of mails which change: [3]."));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(new[] { "offer", "report", "late 1", "late 2" }));
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.EquivalentTo(new[] { "schedule", "mail 0", "mail 1", "mail 2" }));
            Assert.That(content["mailboxes"]![0]!["changed_mail_count"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(content["unconfirmed_mail_count"]!.GetValue<int>(), Is.EqualTo(2), "The model learns that more mails meet the conditions by now.");
            Assert.That(result.MailboxChangeIds, Has.Count.EqualTo(1));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }

        var change = (await mailbox.Service.GetChangesAsync(mailbox.ChatId, CancellationToken.None)).Single();
        await mailbox.Service.UndoAsync(change.Change);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(change.Change.Id, Is.EqualTo(result.MailboxChangeIds[0]));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(inboxBefore.Append("late 1").Append("late 2")));
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "schedule" }));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [Test]
    public async Task AConfirmedMailWhichNoLongerMeetsTheConditionsStaysAsItIs()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 2);
        var tool = this.CreateMoveTool(mailbox);
        var confirmation = await tool.DescribeCallAsync(Arguments(UNREAD_TO_PROJECTS), this.DescriptionContext(mailbox));

        // The user reads one of the mails in another program:
        mailbox.Sync.Inbox.SetFlags("mail 0", @"\Seen");
        await mailbox.SyncAsync();

        await tool.ExecuteAsync(Arguments(UNREAD_TO_PROJECTS), this.RunContext(mailbox, tool, confirmation));

        Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.EquivalentTo(new[] { "schedule", "mail 1" }));
    }

    [Test]
    public async Task WithoutKnowingWhatTheUserAgreedToNothingChanges()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 2);
        var tool = this.CreateMoveTool(mailbox);

        // As when the tool could not describe the call, so that the confirmation showed no more than its arguments:
        var context = this.RunContext(mailbox, tool, new ToolCallDescription([new ToolCallSentence("The AI wants to use the tool.")]));
        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await tool.ExecuteAsync(Arguments(UNREAD_TO_PROJECTS), context));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal!.Message, Does.Contain("could not find out beforehand which mails this changes"));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(1));
        }
    }

    /// <remarks>
    /// The user allowed the tool for the whole chat before, so nobody asked.
    /// </remarks>
    [Test]
    public async Task ACallNobodyHadToConfirmChangesWhatMeetsTheConditionsNow()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 200);
        var tool = this.CreateMarkTool(mailbox);

        var result = await tool.ExecuteAsync(Arguments("""{"set_read":true,"set_flagged":true,"is_unread":true}"""), this.RunContext(mailbox, tool, null));

        var content = result.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailbox.Sync.Inbox.Mails.Count(mail => mail.Flags.Contains(@"\Flagged") && mail.Flags.Contains(@"\Seen")), Is.EqualTo(200));
            Assert.That(content["set_read"]!.GetValue<bool>(), Is.True);
            Assert.That(content["set_flagged"]!.GetValue<bool>(), Is.True);
            Assert.That(content["mailboxes"]![0]!["changed_mail_count"]!.GetValue<int>(), Is.EqualTo(200));
            Assert.That(content.ContainsKey("unconfirmed_mail_count"), Is.False);
            Assert.That(this.progress.Select(step => step.Phase), Does.Contain("Changing mails: 90 of 200").And.Contain("Changing mails: 200 of 200"));
            Assert.That(this.progress.Select(step => step.Share), Is.Ordered);
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "How many mails there are tells something about the mailbox as well.");
        }
    }

    [Test]
    public async Task AStopKeepsWhatChangedSoFarAndSaysSo()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 200);
        var tool = this.CreateMarkTool(mailbox);
        var stopSource = new CancellationTokenSource();
        mailbox.Sync.Mailbox.AfterChange = _ => stopSource.Cancel();

        var result = await tool.ExecuteAsync(Arguments("""{"set_read":true,"is_unread":true}"""), this.RunContext(mailbox, tool, null), stopSource.Token);

        var described = result.JsonContent!["mailboxes"]![0]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailbox.Sync.Inbox.Mails.Count(mail => mail.Flags.Length is 0), Is.EqualTo(110));
            Assert.That(described["changed_mail_count"]!.GetValue<int>(), Is.EqualTo(90));
            Assert.That(described["unchanged_mails"]![0]!.ToJsonString(), Does.Contain("not_reached").And.Contain("110"));
            Assert.That(Issues(described), Does.Contain("The user stopped the call."));
            Assert.That(result.MailboxChangeIds, Has.Count.EqualTo(1), "The user can take back what changed.");
        }
    }

    [Test]
    public async Task AStopBeforeAnythingChangedLeavesNoResult()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 2);
        var tool = this.CreateMarkTool(mailbox);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        var token = stop.Token;

        await Assert.ThatAsync(async () => await tool.ExecuteAsync(Arguments("""{"set_read":true,"is_unread":true}"""), this.RunContext(mailbox, tool, null), token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(mailbox.Sync.Inbox.Mails.Count(mail => mail.Flags.Length is 0), Is.EqualTo(2));
    }

    [Test]
    public async Task TheConfirmationSaysEverythingTheUserHasToKnow()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 0, settings => settings with { MaxAge = MailboxMaxAge.LAST_12_MONTHS });
        mailbox.Sync.Inbox.Add("alter Vertrag", @"\Seen \Flagged", new DateTimeOffset(2020, 1, 2, 9, 0, 0, TimeSpan.Zero));
        mailbox.Sync.Inbox.Add("Prüfung März", @"\Seen \Flagged", DateTimeOffset.UtcNow.AddDays(-1));
        await mailbox.SyncAsync();

        var description = await this.CreateMarkTool(mailbox).DescribeCallAsync(Arguments("""{"set_flagged":false,"set_read":false,"is_flagged":true}"""), this.DescriptionContext(mailbox));

        Assert.That(Show(description), Is.EqualTo(string.Join(' ',
            "The AI wants to mark mails in the mailbox '[Test mailbox]'.",
            "The mails get marked as unread.",
            "The mails lose their flag.",
            "The mails have to be flagged.",
            "Number of mails which change: [2].",
            "These mails: [Prüfung März], [alter Vertrag].",
            "Mails which AI Studio cannot find any more afterward, because they are older than the period it searches: [1].",
            "The change can be undone below the answer.",
            "Allowing this for the whole chat covers every later change of this kind, even of many mails at once.")));
    }

    [Test]
    public async Task OfManyMailsTheConfirmationShowsAFew()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 30);
        this.SettingsManager.ConfigurationData.Tools.AllowApprovingToolsForWholeChat = false;

        var byCondition = await this.CreateMarkTool(mailbox).DescribeCallAsync(Arguments("""{"set_read":true,"folder":"INBOX"}"""), this.DescriptionContext(mailbox));
        var mailIds = (await mailbox.GetMailIdsInAsync("INBOX")).Take(20).ToList();
        var byIds = await this.CreateMarkTool(mailbox).DescribeCallAsync(Arguments(new JsonObject { ["set_flagged"] = true, ["mail_ids"] = new JsonArray([..mailIds.Select(mailId => (JsonNode?)mailId)]) }.ToJsonString()), this.DescriptionContext(mailbox));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CountValues(byCondition, "Some of these mails: {0}."), Is.EqualTo(5));
            Assert.That(Show(byCondition), Does.Contain("Number of mails which change: [30].").And.Contain("Mails which are already as requested: [2]."));
            Assert.That(CountValues(byIds, "These mails: {0}."), Is.EqualTo(20), "Mails the model chose one by one have nothing in common the user could judge by.");
            Assert.That(Show(byIds), Does.Not.Contain("whole chat"), "The user cannot allow a tool for the whole chat here.");
        }
    }

    [Test]
    public async Task MailsWhichCannotChangeAreNamedOneByOne()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 1);
        var tool = this.CreateMarkTool(mailbox);
        var known = await mailbox.FindMailsAsync("mail 0", "offer");
        var unknown = Guid.NewGuid().ToString("D");

        var arguments = Arguments($$"""{"set_read":true,"mail_ids":["{{known[0]}}","{{known[1]}}","{{unknown}}"]}""");
        var confirmation = await tool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox));
        var result = await tool.ExecuteAsync(arguments, this.RunContext(mailbox, tool, confirmation));

        var content = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(confirmation), Does.Contain("Mails which the AI asked for, but which no longer exist: [1]."));
            Assert.That(content["unknown_mail_ids"]!.AsArray().Select(mailId => mailId!.GetValue<string>()), Is.EqualTo(new[] { unknown }));
            Assert.That(content["mailboxes"]![0]!["mails"]!.AsArray().ToDictionary(mail => mail!["mail_id"]!.GetValue<string>(), mail => mail!["result"]!.GetValue<string>()), Is.EquivalentTo(new Dictionary<string, string> { [known[0]] = "changed", [known[1]] = "already_done" }));
        }
    }

    [TestCase("""{"from":"nobody@example.org","target_folder":"Projekte"}""", "No mail in the index of AI Studio meets these conditions")]
    [TestCase("""{"folder":"Projekte","target_folder":"Projekte"}""", "These mails already lie in this folder")]
    public async Task NobodyIsAskedAboutACallWhichChangesNothing(string argumentsJson, string expected)
    {
        await using var mailbox = await this.CreateMailboxAsync();

        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.CreateMoveTool(mailbox), argumentsJson, this.DescriptionContext(mailbox));

        Assert.That(refusal, Does.Contain(expected));
    }

    [Test]
    public async Task MailsWhichAreAlreadyMarkedAskNobodyEither()
    {
        await using var mailbox = await this.CreateMailboxAsync();

        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.CreateMarkTool(mailbox), """{"set_read":true,"folder":"INBOX"}""", this.DescriptionContext(mailbox));

        Assert.That(refusal, Does.Contain("These mails are already marked this way"));
    }

    [Test]
    public async Task MailsOutsideTheChosenFolderAreOffLimits()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var sent = mailbox.Sync.Mailbox.AddFolder("Gesendet", @"\HasNoChildren \Sent");
        sent.Add("answer", string.Empty);
        mailbox.Configure(settings => settings with { RootFolder = "INBOX" });
        await mailbox.SyncAsync();
        this.Offer(mailbox);

        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.CreateMarkTool(mailbox), """{"set_read":true,"special_folder":"sent"}""", this.DescriptionContext(mailbox));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("outside the folder in which AI Studio may change mails"));
            Assert.That(sent.Mails.Single().Flags, Is.Empty);
        }
    }

    [TestCase("""{"folder":"Geheimes Projekt","target_folder":"Projekte"}""", "'folder' names no folder")]
    [TestCase("""{"special_folder":"sent","target_folder":"Projekte"}""", "'special_folder' names no folder")]
    [TestCase("""{"folder":"INBOX","target_folder":"Geheimes Projekt"}""", "'target_folder' names no folder of the mailbox which AI Studio can move mails into")]
    public async Task AFolderWhichDoesNotExistIsRefusedWithoutNamingIt(string argumentsJson, string expected)
    {
        await using var mailbox = await this.CreateMailboxAsync();

        var refusal = await RefusalBeforehandAndInTheRun<ArgumentException>(this.CreateMoveTool(mailbox), argumentsJson, this.DescriptionContext(mailbox));

        Assert.That(refusal, Does.Contain(expected).And.Contain("list_mail_folders").And.Not.Contain("Geheim"), "A refusal may reach the log, which never names a folder.");
    }

    [Test]
    public async Task TheCaseOfATargetFolderDoesNotMatterWhileItIsTheOnlyOne()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 1);

        var single = await this.CreateMoveTool(mailbox).DescribeCallAsync(Arguments("""{"is_unread":true,"target_folder":"PROJEKTE"}"""), this.DescriptionContext(mailbox));
        mailbox.Sync.Mailbox.AddFolder("projekte");
        await mailbox.SyncAsync();
        var several = await RefusalOf<ArgumentException>(this.CreateMoveTool(mailbox), """{"is_unread":true,"target_folder":"PROJEKTE"}""", this.DescriptionContext(mailbox));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(single), Does.Contain("into the folder '[Projekte]'"), "The user sees the folder which is really meant.");
            Assert.That(several, Does.Contain("'target_folder'"));
        }
    }

    [Test]
    public async Task ForeignMailIdsAreNoMails()
    {
        await using var mailbox = await this.CreateMailboxAsync();

        var refusal = await RefusalBeforehandAndInTheRun<ArgumentException>(this.CreateMarkTool(mailbox), $$"""{"set_read":true,"mail_ids":["{{Guid.NewGuid():D}}"]}""", this.DescriptionContext(mailbox));

        Assert.That(refusal, Does.Contain("'mail_ids' names no mail in the mailboxes you may change"));
    }

    [Test]
    public async Task AProviderWhichMayNotReadTheMailboxCannotChangeItEither()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 1);

        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.CreateMoveTool(mailbox), UNREAD_TO_PROJECTS, this.DescriptionContext(mailbox, ConfidenceLevel.LOW));
        var function = await this.CreateMoveTool(mailbox).ResolveFunctionAsync(this.CreateMoveTool(mailbox).GetDefinition(), new ToolResolutionContext { Provider = ToolCapableProvider(), Component = AIStudio.Tools.Components.CHAT, ProviderConfidence = ConfidenceLevel.LOW, ChatThread = new() });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("No mailbox can be changed in this chat right now."));
            Assert.That(function, Is.Null, "The model does not even learn that the tool exists.");
        }
    }

    [Test]
    public async Task AServerWhichCannotMoveSafelyEndsTheCallWithTheReason()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(MailboxSync.CAPABILITIES + " MOVE", mailCount: 1);
        await mailbox.SyncAsync();
        this.Offer(mailbox);
        var tool = this.CreateMoveTool(mailbox);

        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await tool.ExecuteAsync(Arguments(UNREAD_TO_PROJECTS), this.RunContext(mailbox, tool, null)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal!.Message, Does.Contain("cannot move single mails safely"));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task OnlyTheConfirmedMailsGetDeletedAndTheUserCanBringThemBack()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 3);
        var inboxBefore = mailbox.Sync.Inbox.Mails.Select(mail => mail.Name).ToList();
        var tool = this.CreateDeleteTool(mailbox);

        var confirmation = await tool.DescribeCallAsync(Arguments(UNREAD), this.DescriptionContext(mailbox));
        mailbox.Sync.Inbox.Add("late", string.Empty);
        await mailbox.SyncAsync();

        var result = await tool.ExecuteAsync(Arguments(UNREAD), this.RunContext(mailbox, tool, confirmation));
        var content = result.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailbox.DeletedMails.Mails.Select(mail => mail.Name), Is.EquivalentTo(new[] { "mail 0", "mail 1", "mail 2" }));
            Assert.That(content["mailboxes"]![0]!["changed_mail_count"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(content["mailboxes"]![0]!["deletion_folder"]!.GetValue<string>(), Is.EqualTo(MailDeletionFolder.DEFAULT_NAME), "The model can tell the user where to look.");
            Assert.That(content["unconfirmed_mail_count"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(result.MailboxChangeIds, Has.Count.EqualTo(1));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }

        var change = (await mailbox.Service.GetChangesAsync(mailbox.ChatId, CancellationToken.None)).Single();
        await mailbox.Service.UndoAsync(change.Change);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(inboxBefore.Append("late")));
            Assert.That(mailbox.DeletedMails.Mails, Is.Empty);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task TheConfirmationOfADeletionSaysWhereTheMailsGo([Values] bool namesFolder)
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 1);
        mailbox.Sync.Projects.Add("mail 0", string.Empty);
        await mailbox.SyncAsync();

        var description = await this.CreateDeleteTool(mailbox).DescribeCallAsync(Arguments(namesFolder ? """{"is_unread":true,"folder":"INBOX"}""" : UNREAD), this.DescriptionContext(mailbox));

        IReadOnlyList<string> expected =
        [
            "The AI wants to delete mails of the mailbox '[Test mailbox]'.",
            $"AI Studio moves the mails into the folder '[{MailDeletionFolder.DEFAULT_NAME}]' and removes none of them for good.",
            "The mails have to be unread.",
            ..namesFolder ? ["The mails have to lie in the folder '[INBOX]', not in one of its subfolders."] : Array.Empty<string>(),
            "Number of mails which change: [1].",
            "These mails: [mail 0].",
            ..namesFolder ? ["Mails which also lie in another folder stay there."] : Array.Empty<string>(),
            "The mails can be brought back below the answer as long as they lie in the folder for deleted mails.",
        ];

        Assert.That(Show(description), Is.EqualTo(string.Join(' ', expected)), "Nobody can allow deleting mails for the whole chat, so the confirmation does not speak of it.");
    }

    [Test]
    public async Task TheModelLearnsThatDeletedMailsStillLieElsewhere()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 1);
        mailbox.Sync.Projects.Add("mail 0", string.Empty);
        await mailbox.SyncAsync();
        var tool = this.CreateDeleteTool(mailbox);
        var arguments = Arguments("""{"is_unread":true,"folder":"INBOX"}""");

        var result = await tool.ExecuteAsync(arguments, this.RunContext(mailbox, tool, await tool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox))));

        Assert.That(Issues(result.JsonContent!["mailboxes"]![0]!), Does.Contain("1 of the deleted mails also lie in another folder of the user, where they stay."));
    }

    /// <remarks>
    /// On such a server, every other folder leaves the mails among all mails, where anybody still finds them.
    /// </remarks>
    [Test]
    public async Task NobodyIsAskedToDeleteMailsBeforeTheUserChoseTheTrash()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 1);
        mailbox.Sync.Mailbox.AddFolder("Alle Nachrichten", @"\HasNoChildren \All").Add("mail 0", string.Empty);
        mailbox.Sync.Mailbox.AddFolder("Papierkorb", @"\HasNoChildren \Trash");
        await mailbox.SyncAsync();
        this.Offer(mailbox);

        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.CreateDeleteTool(mailbox), UNREAD, this.DescriptionContext(mailbox));

        this.SettingsManager.ConfigurationData.Mailboxes.Clear();
        mailbox.Configure(settings => settings with { DeletionFolder = "Papierkorb" });
        this.Offer(mailbox);
        var description = await this.CreateDeleteTool(mailbox).DescribeCallAsync(Arguments(UNREAD), this.DescriptionContext(mailbox));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Is.EqualTo(MailboxChangeTexts.DescribeFailure(MailboxChangeStatus.DELETION_FOLDER_NOT_CHOSEN)));
            Assert.That(Show(description), Does.Contain("into the folder '[Papierkorb]'"));
        }
    }

    [Test]
    public async Task WithoutAConfirmationNothingGetsDeleted()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 1);
        var tool = this.CreateDeleteTool(mailbox);

        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await tool.ExecuteAsync(Arguments(UNREAD), this.RunContext(mailbox, tool, null)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal!.Message, Does.Contain("deleted only after a confirmation"));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(3));
        }
    }

    [Test]
    public async Task TheLogNamesNoFolderAndNoSubject([Values] bool deletes)
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 2);
        IToolImplementation tool = deletes ? this.CreateDeleteTool(mailbox) : this.CreateMoveTool(mailbox);
        var arguments = Arguments(deletes ? UNREAD : UNREAD_TO_PROJECTS);

        await tool.ExecuteAsync(arguments, this.RunContext(mailbox, tool, await tool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox))));

        var lines = string.Join('\n', this.log.Entries.Concat(mailbox.Log.Entries).Select(entry => entry.Message));
        Assert.That(lines, Does.Contain("Changing mails finished").And.Not.Contain("Projekte").And.Not.Contain("INBOX").And.Not.Contain("mail 0").And.Not.Contain(MailDeletionFolder.DEFAULT_NAME));
    }

    /// <summary>
    /// Creates a mailbox which is in the index, and which the tools of this test offer.
    /// </summary>
    private async Task<ChangeableMailbox> CreateMailboxAsync(int mailCount = 0, Func<DataSourceMailbox, DataSourceMailbox>? change = null)
    {
        var mailbox = await ChangeableMailbox.CreateAsync(mailCount: mailCount);
        mailbox.Configure(change ?? (settings => settings));
        await mailbox.SyncAsync();
        this.Offer(mailbox);
        return mailbox;
    }

    private void Offer(ChangeableMailbox mailbox)
    {
        mailbox.Configure(settings => settings with { ConfidenceLevel = ConfidenceLevel.MEDIUM });
        var data = this.SettingsManager.ConfigurationData;
        data.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        data.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
        data.EmbeddingProviders.Add(MailboxSync.EmbeddingProvider);
        data.Mailboxes.Add(mailbox.Sync.Configured!.Value);
    }

    private MarkMailsTool CreateMarkTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, this.log);

    private MoveMailsTool CreateMoveTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, this.log);

    private DeleteMailsTool CreateDeleteTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, this.log);

    // Finding the mailboxes a provider may read needs none of its other services:
    private MailboxRetrievalService CreateRetrievalService() => new(this.SettingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance);

    private ToolCallDescriptionContext DescriptionContext(ChangeableMailbox mailbox, ConfidenceLevel confidence = ConfidenceLevel.HIGH) =>
        Context(chatThread: new ChatThread { ChatId = mailbox.ChatId }, confidence: confidence, settingsManager: this.SettingsManager);

    /// <param name="mailbox">The mailbox.</param>
    /// <param name="tool">The tool.</param>
    /// <param name="confirmation">What the user agreed to, or null when nobody asked.</param>
    private ToolExecutionContext RunContext(ChangeableMailbox mailbox, IToolImplementation tool, ToolCallDescription? confirmation) => new()
    {
        Definition = tool.GetDefinition(),
        ChatThread = new ChatThread { ChatId = mailbox.ChatId },
        Provider = new NoProvider(),
        ProviderConfidence = ConfidenceLevel.HIGH,
        SettingsManager = this.SettingsManager,
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        ConfirmedCall = confirmation is null ? null : new ProposedToolCall("{}", tool.ApprovalRequirement, confirmation, null),
        ReportProgress = this.progress.Add,
    };

    private static IEnumerable<string> Issues(JsonNode mailbox) => mailbox["issues"]!.AsArray().Select(issue => issue!.GetValue<string>());

    private static int CountValues(ToolCallDescription? description, string template) => ToolCallSentenceTemplate.Render([description!.Sentences.Single(sentence => sentence.Template == template)]).Count(part => part.IsValue);

    private sealed class ToolLog : LogRecorder, ILogger<MarkMailsTool>, ILogger<MoveMailsTool>, ILogger<DeleteMailsTool>;
}