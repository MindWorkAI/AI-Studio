using System.Text.Json.Nodes;

using AIStudio.Tests.Tools.Mail;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks Create Mail Folder and Rename Mail Folder from the confirmation to the result, at a scripted mail server.
/// </summary>
/// <remarks>
/// Nobody can undo either of them in AI Studio. So only the folder which the confirmation named may change, and whatever is
/// bound to fail ends before the user is asked. MailboxFolderServiceTests check how the server, the index, and the journal
/// get along.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class MailFolderToolsTests : MailboxChangeToolTestBase
{
    private const string CREATE_REPORTS = """{"name":"Ablage"}""";
    private const string RENAME_PROJECTS = """{"folder":"Projekte","new_name":"Ablage"}""";

    [Test]
    public async Task ANewFolderTakesMailsRightAway()
    {
        await using var mailbox = await this.CreateMailboxAsync(mailCount: 1);
        var tool = this.CreateFolderCreationTool(mailbox);
        var arguments = Arguments("""{"name":"2026","parent_folder":"Projekte"}""");

        var confirmation = await tool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox));
        var result = await tool.ExecuteAsync(arguments, this.RunContext(mailbox, tool, confirmation));
        var content = result.JsonContent!.AsObject();
        var moveTool = this.CreateMoveTool(mailbox);
        await moveTool.ExecuteAsync(Arguments(new JsonObject { ["is_unread"] = true, ["target_folder"] = content["folder"]!.GetValue<string>() }.ToJsonString()), this.RunContext(mailbox, moveTool, null));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(confirmation), Does.Contain("create the folder '[2026]' in the mailbox '[Test mailbox]'").And.Contain("goes into the folder '[Projekte]'").And.Contain("There is no undo"));
            Assert.That(content["result"]!.GetValue<string>(), Is.EqualTo("created"));
            Assert.That(content["name"]!.GetValue<string>(), Is.EqualTo("2026"));
            Assert.That(content["parent_folder"]!.GetValue<string>(), Is.EqualTo("Projekte"));
            Assert.That(content["folder"]!.GetValue<string>(), Is.EqualTo("Projekte/2026"));
            Assert.That(content.ContainsKey("issues"), Is.False);
            Assert.That(content.ContainsKey("sync_requested"), Is.False, "There is nothing to wait for.");
            Assert.That(result.MailboxChangeIds, Is.Empty, "The user finds nothing below the answer which could be undone.");
            Assert.That(mailbox.Sync.Mailbox.Folders.Single(folder => folder.Name == "Projekte/2026").Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "mail 0" }));
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    /// <remarks>
    /// "Kunden" only groups other folders. It holds no mails, so the index knows it by the paths of the folders inside it alone.
    /// </remarks>
    [TestCase("", null, "top level of the mailbox", ExpectedResult = "Ablage")]
    [TestCase("Projekte", null, "into the folder '[Projekte]'", ExpectedResult = "Projekte/Ablage")]
    [TestCase("", "Kunden", "into the folder '[Kunden]'", ExpectedResult = "Kunden/Ablage")]
    [TestCase("", "kunden/nord", "into the folder '[Kunden/Nord]'", ExpectedResult = "Kunden/Nord/Ablage")]
    public async Task<string> TheConfirmationSaysWhereTheFolderGoes(string rootFolder, string? parentFolder, string expectedText)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder("Kunden", @"\Noselect \HasChildren");
        mailbox.Sync.Mailbox.AddFolder("Kunden/Nord");
        mailbox.Configure(settings => settings with { RootFolder = rootFolder });
        await mailbox.SyncAsync();
        this.Offer(mailbox);
        var tool = this.CreateFolderCreationTool(mailbox);
        var arguments = new JsonObject { ["name"] = "Ablage" };
        if (parentFolder is not null)
            arguments["parent_folder"] = parentFolder;

        var confirmation = await tool.DescribeCallAsync(Arguments(arguments.ToJsonString()), this.DescriptionContext(mailbox));
        var result = await tool.ExecuteAsync(Arguments(arguments.ToJsonString()), this.RunContext(mailbox, tool, confirmation));
        var folder = result.JsonContent!["folder"]!.GetValue<string>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(confirmation), Does.Contain(expectedText));
            Assert.That(mailbox.Sync.Mailbox.Folders.Select(serverFolder => serverFolder.Name), Does.Contain(folder));
        }

        return folder;
    }

    [Test]
    public async Task AFolderGetsAnotherNameAndKeepsItsMails()
    {
        await using var mailbox = await this.CreateMailboxAsync();
        var tool = this.CreateFolderRenamingTool(mailbox);

        var confirmation = await tool.DescribeCallAsync(Arguments(RENAME_PROJECTS), this.DescriptionContext(mailbox));
        var result = await tool.ExecuteAsync(Arguments(RENAME_PROJECTS), this.RunContext(mailbox, tool, confirmation));

        var content = result.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(confirmation), Does.Contain("rename the folder '[Projekte]' of the mailbox '[Test mailbox]'").And.Contain("new name of the folder is '[Ablage]'").And.Contain("Rules of the mail server").And.Contain("There is no undo"));
            Assert.That(content["result"]!.GetValue<string>(), Is.EqualTo("renamed"));
            Assert.That(content["old_folder"]!.GetValue<string>(), Is.EqualTo("Projekte"));
            Assert.That(content["folder"]!.GetValue<string>(), Is.EqualTo("Ablage"));
            Assert.That(content.ContainsKey("issues"), Is.False);
            Assert.That(mailbox.Sync.Projects.Name, Is.EqualTo("Ablage"));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    /// <remarks>
    /// The model wrote the name in lowercase. While the user thought about it, a folder appeared which fits better.
    /// </remarks>
    [Test]
    public async Task TheRunKeepsToTheFolderTheUserAgreedTo()
    {
        await using var mailbox = await this.CreateMailboxAsync();
        var tool = this.CreateFolderRenamingTool(mailbox);
        var arguments = Arguments("""{"folder":"projekte","new_name":"Ablage"}""");

        var confirmation = await tool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox));
        var otherFolder = mailbox.Sync.Mailbox.AddFolder("projekte");
        await mailbox.SyncAsync();
        await tool.ExecuteAsync(arguments, this.RunContext(mailbox, tool, confirmation));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailbox.Sync.Projects.Name, Is.EqualTo("Ablage"));
            Assert.That(otherFolder.Name, Is.EqualTo("projekte"));
        }
    }

    /// <remarks>
    /// The first case is a run around the loop, the second one a tool which could not describe the call, so that the
    /// confirmation showed no more than its arguments.
    /// </remarks>
    [Test]
    public async Task WithoutKnowingWhatTheUserAgreedToNoFolderGetsAnotherName([Values] bool wasConfirmed)
    {
        await using var mailbox = await this.CreateMailboxAsync();
        FailOnChanges(mailbox);
        var tool = this.CreateFolderRenamingTool(mailbox);
        var confirmation = wasConfirmed ? new ToolCallDescription([new ToolCallSentence("The AI wants to use the tool.")]) : null;

        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await tool.ExecuteAsync(Arguments(RENAME_PROJECTS), this.RunContext(mailbox, tool, confirmation)));

        Assert.That(refusal!.Message, Does.EndWith("so nothing changed."));
    }

    /// <remarks>
    /// The user allowed the tool for the whole chat before, so nobody asked.
    /// </remarks>
    [Test]
    public async Task OnlyCreatingFoldersCanBeAllowedForTheWholeChat()
    {
        await using var mailbox = await this.CreateMailboxAsync();
        this.SettingsManager.ConfigurationData.Tools.AllowApprovingToolsForWholeChat = true;
        var tool = this.CreateFolderCreationTool(mailbox);

        var creating = Show(await tool.DescribeCallAsync(Arguments(CREATE_REPORTS), this.DescriptionContext(mailbox)));
        var renaming = Show(await this.CreateFolderRenamingTool(mailbox).DescribeCallAsync(Arguments(RENAME_PROJECTS), this.DescriptionContext(mailbox)));
        var result = await tool.ExecuteAsync(Arguments(CREATE_REPORTS), this.RunContext(mailbox, tool, null));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(creating, Does.Contain("Allowing this for the whole chat covers every further folder"));
            Assert.That(renaming, Does.Not.Contain("whole chat"));
            Assert.That(result.JsonContent!["folder"]!.GetValue<string>(), Is.EqualTo("Ablage"));
        }
    }

    [TestCase("INBOX", "")]
    [TestCase("Gesendet", "")]
    [TestCase("Projekte", "Projekte")]
    public async Task NobodyIsAskedAboutAFolderWhichKeepsItsName(string folder, string rootFolder)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder("Gesendet", @"\Sent");
        mailbox.Configure(settings => settings with { RootFolder = rootFolder });
        await mailbox.SyncAsync();
        this.Offer(mailbox);

        var refusal = await RefusalOf<ToolExecutionBlockedException>(this.CreateFolderRenamingTool(mailbox), new JsonObject { ["folder"] = folder, ["new_name"] = "Ablage" }.ToJsonString(), this.DescriptionContext(mailbox));

        Assert.That(refusal, Is.EqualTo(MailboxChangeTexts.DescribeFailure(MailboxChangeStatus.FOLDER_KEEPS_NAME)));
    }

    [TestCase("Projekte/2026")]
    [TestCase(@"Projekte\2026")]
    [TestCase("Alles*")]
    [TestCase("100 %")]
    public async Task ANameIsNoPath(string name)
    {
        await using var mailbox = await this.CreateMailboxAsync();
        FailOnChanges(mailbox);

        var creating = await RefusalBeforehandAndInTheRun<ArgumentException>(this.CreateFolderCreationTool(mailbox), new JsonObject { ["name"] = name }.ToJsonString(), this.DescriptionContext(mailbox));
        var renaming = await RefusalBeforehandAndInTheRun<ArgumentException>(this.CreateFolderRenamingTool(mailbox), new JsonObject { ["folder"] = "Projekte", ["new_name"] = name }.ToJsonString(), this.DescriptionContext(mailbox));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(creating, Does.Contain("'name' must be the name of a single folder").And.Contain("'parent_folder'").And.Not.Contain(name));
            Assert.That(renaming, Does.Contain("'new_name' must be the name of a single folder").And.Contain("stays where it is").And.Not.Contain(name));
        }
    }

    /// <remarks>
    /// The index holds the sent mails of a mailbox which is limited to another folder, but AI Studio changes nothing there.
    /// The name stays out of the refusal, since a refusal may reach the log.
    /// </remarks>
    [TestCase("", "Urlaub")]
    [TestCase("Projekte", "Gesendet")]
    public async Task AFolderWhichAIStudioMayNotChangeIsRefusedWithoutNamingIt(string rootFolder, string folder)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder("Gesendet", @"\Sent");
        mailbox.Configure(settings => settings with { RootFolder = rootFolder });
        await mailbox.SyncAsync();
        this.Offer(mailbox);

        var creating = await RefusalBeforehandAndInTheRun<ArgumentException>(this.CreateFolderCreationTool(mailbox), new JsonObject { ["name"] = "Ablage", ["parent_folder"] = folder }.ToJsonString(), this.DescriptionContext(mailbox));
        var renaming = await RefusalOf<ArgumentException>(this.CreateFolderRenamingTool(mailbox), new JsonObject { ["folder"] = folder, ["new_name"] = "Ablage" }.ToJsonString(), this.DescriptionContext(mailbox));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(creating, Does.Contain("'parent_folder' names no folder").And.Contain("list_mail_folders").And.Not.Contain(folder));
            Assert.That(renaming, Does.Contain("'folder' names no folder").And.Contain("list_mail_folders").And.Not.Contain(folder));
        }
    }

    /// <remarks>
    /// The server keeps the letter and its dots apart, while the model writes one character.
    /// </remarks>
    [Test]
    public async Task AnUmlautFitsHoweverTheServerWritesIt()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var folder = mailbox.Sync.Mailbox.AddFolder("Pru&Awg-fung");
        await mailbox.SyncAsync();
        this.Offer(mailbox);
        var tool = this.CreateFolderRenamingTool(mailbox);
        var arguments = Arguments("""{"folder":"Prüfung","new_name":"日本"}""");

        var confirmation = await tool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox));
        var result = await tool.ExecuteAsync(arguments, this.RunContext(mailbox, tool, confirmation));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(confirmation), Does.Contain("rename the folder '[Pru\u0308fung]'"));
            Assert.That(result.JsonContent!["folder"]!.GetValue<string>(), Is.EqualTo("日本"));
            Assert.That(folder.Name, Is.EqualTo("&ZeVnLA-"));
        }
    }

    [Test]
    public async Task WithSeveralMailboxesTheModelSaysWhichOne()
    {
        await using var mailbox = await this.CreateMailboxAsync();
        this.SettingsManager.ConfigurationData.Mailboxes.Add(mailbox.Sync.Configured!.Value with { Num = 2, Id = ChangeableMailbox.OTHER_MAILBOX_ID, Name = "Second test mailbox" });
        var tool = this.CreateFolderCreationTool(mailbox);

        var refusal = await RefusalBeforehandAndInTheRun<ArgumentException>(tool, CREATE_REPORTS, this.DescriptionContext(mailbox));
        var confirmation = await tool.DescribeCallAsync(Arguments($$"""{"name":"Ablage","mailbox_ids":["{{MailboxSync.MAILBOX_ID}}"]}"""), this.DescriptionContext(mailbox));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("'mailbox_ids' must name exactly one mailbox"));
            Assert.That(Show(confirmation), Does.Contain("in the mailbox '[Test mailbox]'"));
        }
    }

    /// <remarks>
    /// Another mail program created the folder since the last sync, so the index does not know it yet.
    /// </remarks>
    [Test]
    public async Task AFolderWhichExistsEndsTheCallWithTheReason()
    {
        await using var mailbox = await this.CreateMailboxAsync();
        mailbox.Sync.Mailbox.AddFolder("Ablage");
        FailOnChanges(mailbox);
        var tool = this.CreateFolderCreationTool(mailbox);

        var confirmation = await tool.DescribeCallAsync(Arguments(CREATE_REPORTS), this.DescriptionContext(mailbox));
        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await tool.ExecuteAsync(Arguments(CREATE_REPORTS), this.RunContext(mailbox, tool, confirmation)));

        Assert.That(refusal!.Message, Is.EqualTo("There is already a folder with this name in the same place."));
    }

    /// <remarks>
    /// The server may have carried the command out. So the model gets a result instead of a refusal, and does not try again.
    /// </remarks>
    [Test]
    public async Task AnOpenEndIsAResult([Values] bool isRenaming)
    {
        await using var mailbox = await this.CreateMailboxAsync();
        var server = mailbox.Sync.Mailbox;
        server.AfterChange = _ =>
        {
            server.RefusesConnections = true;
            throw new IOException("The connection broke.");
        };

        IToolImplementation tool = isRenaming ? this.CreateFolderRenamingTool(mailbox) : this.CreateFolderCreationTool(mailbox);
        var arguments = Arguments(isRenaming ? RENAME_PROJECTS : CREATE_REPORTS);
        var result = await tool.ExecuteAsync(arguments, this.RunContext(mailbox, tool, await tool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox))));

        var content = result.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content["result"]!.GetValue<string>(), Is.EqualTo("unclear"));
            Assert.That(content.ContainsKey("folder"), Is.False);
            Assert.That(content["sync_requested"]!.GetValue<bool>(), Is.True);
            Assert.That(Issues(content).Single(), Does.Contain("Do not repeat the call.").And.Contain("list_mail_folders"));
        }
    }

    [Test]
    public async Task AStopBeforeTheCommandChangesNothing()
    {
        await using var mailbox = await this.CreateMailboxAsync();
        FailOnChanges(mailbox);
        var tool = this.CreateFolderCreationTool(mailbox);
        var context = this.RunContext(mailbox, tool, null);

        Assert.That(async () => await tool.ExecuteAsync(Arguments(CREATE_REPORTS), context, new CancellationToken(true)), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void TheModelLearnsWhatItsOtherToolsDoNotKnowYet([Values] bool isRenaming, [Values] bool isSyncRequested)
    {
        var call = new MailFolderCall(new() { Id = MailboxSync.MAILBOX_ID, Name = "Test mailbox" }, "Projekte", "Ablage", isRenaming);

        var content = MailFolderResults.Describe(call, "Projekte", new MailFolderOutcome(MailboxChangeStatus.DONE, "Ablage", IsIndexBehind: true, IsSyncRequested: isSyncRequested, LostEarlierChanges: isRenaming));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(content["folder"]!.GetValue<string>(), Is.EqualTo("Ablage"));
            Assert.That(content["sync_requested"]!.GetValue<bool>(), Is.EqualTo(isSyncRequested));
            Assert.That(Issues(content), Has.One.Contains("before the next sync"));
            Assert.That(Issues(content), isRenaming ? Has.One.Contains("can no longer undo") : Has.None.Contains("can no longer undo"));
            Assert.That(Issues(content), isSyncRequested ? Has.None.Contains("No sync could be started") : Has.One.Contains("No sync could be started"));
        }
    }

    [Test]
    public async Task TheLogNamesNoFolder()
    {
        await using var mailbox = await this.CreateMailboxAsync();
        var creationTool = this.CreateFolderCreationTool(mailbox);
        var renamingTool = this.CreateFolderRenamingTool(mailbox);
        var arguments = Arguments("""{"folder":"Ablage","new_name":"Archiv"}""");

        await creationTool.ExecuteAsync(Arguments(CREATE_REPORTS), this.RunContext(mailbox, creationTool, null));
        await renamingTool.ExecuteAsync(arguments, this.RunContext(mailbox, renamingTool, await renamingTool.DescribeCallAsync(arguments, this.DescriptionContext(mailbox))));

        var lines = string.Join('\n', this.Log.Entries.Concat(mailbox.Log.Entries).Select(entry => entry.Message));
        Assert.That(lines, Does.Contain("Changing a mail folder finished").And.Not.Contain("Ablage").And.Not.Contain("Archiv").And.Not.Contain(MailDeletionFolder.DEFAULT_NAME));
    }

    private static void FailOnChanges(ChangeableMailbox mailbox) => mailbox.Sync.Mailbox.BeforeChange = command => Assert.Fail($"The server got the command '{command}'.");
}