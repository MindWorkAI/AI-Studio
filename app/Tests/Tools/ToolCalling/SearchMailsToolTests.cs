using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what Search Mails offers, what it accepts, and what a chat has to keep once it searched.
/// </summary>
/// <remarks>
/// The tool belongs to a preview, so it must not show up before the user switched it on. Once it
/// searched, the content of a mailbox is in the chat, and from then on the chat has to keep to what
/// that mailbox demands: no less trusted provider, and data going no further than the mailbox
/// allows. A mailbox must never reach a model another way, through Semantic Search above all.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class SearchMailsToolTests : ToolRegistryTestBase
{
    private static readonly DataSourceMailbox WORK = new()
    {
        Num = 1,
        Id = "9e4b2c7a-1d3f-4a8e-b6c5-2f0d7e1b3a64",
        Name = "Work",
        ConfidenceLevel = ConfidenceLevel.MEDIUM,
        OutboundDataRestriction = OutboundDataRestriction.ONLY_LINKS_FROM_CHAT,
        MaxMatches = 10,
    };

    private static readonly DataSourceMailbox PRIVATE = new()
    {
        Num = 2,
        Id = "4c8d1e6b-3a9f-4b2c-8e7d-5f1a0b9c2d36",
        Name = "Private",
        ConfidenceLevel = ConfidenceLevel.HIGH,
        OutboundDataRestriction = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES,
        MaxMatches = 5,
    };

    [Test]
    public void TheToolExistsOnlyWhileBothPreviewsAreSwitchedOn()
    {
        var tool = this.Tool();
        var withoutPreviews = tool.IsAvailable;

        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        var withLocalRagOnly = tool.IsAvailable;

        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
        var withBoth = tool.IsAvailable;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutPreviews, Is.False);
            Assert.That(withLocalRagOnly, Is.False, "Mailboxes are a preview of their own, on top of local RAG.");
            Assert.That(withBoth, Is.True);
        }
    }

    [Test]
    public void AMailboxOnAServerTheOrganizationDoesNotAllowIsNotOffered()
    {
        //
        // Readable in every other respect, so that only the rule of the organization can keep it out:
        //
        var embeddingProvider = new EmbeddingProvider(1, "6c3f9e2a-4b1d-4e8f-a7c5-2d0b8e1f3a96", "Test embeddings", LLMProviders.OPEN_AI, new("text-embedding-3-small", "text-embedding-3-small"));
        this.SettingsManager.ConfigurationData.EmbeddingProviders.Add(embeddingProvider);
        this.SettingsManager.ConfigurationData.Mailboxes.Add(WORK with { Host = "imap.example.com", EmbeddingId = embeddingProvider.Id, ConfidenceLevel = ConfidenceLevel.VERY_LOW });
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
        var retrievalService = new MailboxRetrievalService(this.SettingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance);

        var withoutRule = retrievalService.GetReadableMailboxes(ConfidenceLevel.HIGH);
        this.SettingsManager.ConfigurationData.MailboxSettings.AllowOnlyOrganizationMailServers = true;
        var withRule = retrievalService.GetReadableMailboxes(ConfidenceLevel.HIGH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutRule.Select(mailbox => mailbox.Id), Is.EqualTo(new[] { WORK.Id }));
            Assert.That(withRule, Is.Empty, "The organization offers no mail server here, so no mailbox is on one of them.");
        }
    }

    [Test]
    public async Task WithoutAMailboxTheToolAsksForOne()
    {
        var tool = this.Tool();
        var withoutMailbox = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string>());

        this.SettingsManager.ConfigurationData.Mailboxes.Add(WORK);
        var withMailbox = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutMailbox?.IsConfigured, Is.False, "The selection shows the tool as not set up, with what to do about it.");
            Assert.That(withoutMailbox?.Message, Is.Not.Empty);
            Assert.That(withMailbox, Is.Null);
        }
    }

    [Test]
    public async Task TheRegistryTakesTheDefinition()
    {
        var registry = this.CreateRegistry(new TestTool(this.Tool().GetDefinition()));

        var runnableTools = await registry.GetRunnableToolsAsync(this.ContextFor(ToolCapableProvider()), [ToolSelectionRules.SEARCH_MAILS_TOOL_ID], mayRunTools: true);

        Assert.That(runnableTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_MAILS_TOOL_ID }), "The registry drops a definition it cannot accept, with no more than a warning in the log.");
    }

    [Test]
    public void TheToolKeepsToTheRulesOfAMailbox()
    {
        var tool = this.Tool();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new MailboxToolCollection().GetDefinition().ToolIds, Does.Contain(ToolSelectionRules.SEARCH_MAILS_TOOL_ID), "The mailbox collection states the confidence the tool needs.");
            Assert.That(tool.OutboundData, Is.EqualTo(ToolOutboundData.CONFIGURED_SERVICE), "The query goes to the embedding provider, so a restricted chat may still search.");
            Assert.That(tool.ResultFiltering, Is.EqualTo(ToolResultFiltering.BY_TOOL),"Mails are written by others.");
        }
    }

    [Test]
    public void TheFunctionOffersExactlyTheMailboxesGiven()
    {
        var function = SearchMailsTool.DescribeMailboxes(this.Tool().GetDefinition().Function, [WORK, PRIVATE]);
        var properties = JsonNode.Parse(function.Parameters.GetRawText())!["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.DescriptionForLLM, Does.Contain($"- id={WORK.Id}, name='Work'\n"));
            Assert.That(function.DescriptionForLLM, Does.EndWith($"- id={PRIVATE.Id}, name='Private'"));
            Assert.That(function.DescriptionForLLM, Does.Not.Contain("per page").And.Not.Contain("last page"), "How many mails a page holds depends on how long they are, so each result tells whether a further page holds more.");
            Assert.That(properties[MailToolArguments.MAILBOX_IDS_ARGUMENT]!["items"]!["enum"]!.AsArray().Select(id => id!.GetValue<string>()), Is.EqualTo(new[] { WORK.Id, PRIVATE.Id }));
            Assert.That(properties["query"], Is.Not.Null);
            Assert.That(properties["page"], Is.Not.Null);
        }
    }

    [Test]
    public void WithoutAQueryTheMailsAreListed()
    {
        var request = SearchMailsTool.ReadRequest(Arguments("""{"is_unread":true}"""), [WORK, PRIVATE], TimeZoneInfo.Utc);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(request.Query, Is.Null);
            Assert.That(request.Mailboxes.Select(mailbox => mailbox.Id), Is.EqualTo(new[] { WORK.Id, PRIVATE.Id }));
            Assert.That(request.Conditions.Filter.IsUnread, Is.True);
            Assert.That(request.Page, Is.EqualTo(1));
        }
    }

    [Test]
    public void AnEmptyQueryIsRefusedWithTheWayToListTheMails()
    {
        var message = Refusal(() => SearchMailsTool.ReadRequest(Arguments("""{"query":"  "}"""), [WORK], TimeZoneInfo.Utc));

        Assert.That(message, Does.Contain("'query' must not be empty").And.Contain("Leave it out to list the mails meeting the conditions"));
    }

    [Test]
    public void APageAfterTheFirstNeedsExactlyOneMailbox()
    {
        var message = Refusal(() => SearchMailsTool.ReadRequest(Arguments("""{"page":2}"""), [WORK, PRIVATE], TimeZoneInfo.Utc));
        var request = SearchMailsTool.ReadRequest(Arguments($$"""{"page":2,"mailbox_ids":["{{WORK.Id}}"]}"""), [WORK, PRIVATE], TimeZoneInfo.Utc);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain("exactly one mailbox"), "The mailboxes have pages of different sizes.");
            Assert.That(request.Page, Is.EqualTo(2));
        }
    }

    [Test]
    public void APageBeyondAnyASearchCanHaveIsRefusedBeforeSearching()
    {
        // Nine pages of ten mails each, and a page holds at least one mail:
        var message = Refusal(() => SearchMailsTool.ReadRequest(Arguments($$"""{"page":91,"mailbox_ids":["{{WORK.Id}}"]}"""), [WORK, PRIVATE], TimeZoneInfo.Utc));
        var request = SearchMailsTool.ReadRequest(Arguments($$"""{"page":90,"mailbox_ids":["{{WORK.Id}}"]}"""), [WORK, PRIVATE], TimeZoneInfo.Utc);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain("must be at most 90"));
            Assert.That(request.Page, Is.EqualTo(90), "Whether the search has that many pages only the search finds out.");
        }
    }

    [Test]
    public void ASearchWhichBroughtNothingRequiresNothing()
    {
        var (confidence, outboundData) = MailToolResults.GetRequirements([], ConfidenceLevel.MEDIUM, OutboundDataRestriction.UNRESTRICTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(confidence, Is.EqualTo(ConfidenceLevel.NONE));
            Assert.That(outboundData, Is.EqualTo(OutboundDataRequirement.NONE));
        }
    }

    [Test]
    public void TheStrictestMailboxDecides()
    {
        var (confidence, outboundData) = MailToolResults.GetRequirements([WORK, PRIVATE], ConfidenceLevel.MEDIUM, OutboundDataRestriction.UNRESTRICTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(confidence, Is.EqualTo(ConfidenceLevel.HIGH), "The private mail is in the chat now, so a provider has to be trusted as much as that mailbox asks.");
            Assert.That(outboundData, Is.EqualTo(new OutboundDataRequirement(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, PRIVATE.Id)));
        }
    }

    [Test]
    public void AMailboxWhichAsksForLessThanTheToolStillRaisesTheChatToTheTool()
    {
        var (confidence, _) = MailToolResults.GetRequirements([WORK with { ConfidenceLevel = ConfidenceLevel.VERY_LOW }], ConfidenceLevel.MEDIUM, OutboundDataRestriction.UNRESTRICTED);

        Assert.That(confidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "Otherwise, the user could switch to a provider which may not search the mailboxes, and it would read the mails in the chat.");
    }

    [Test]
    public void OnATieTheFirstMailboxIsNamed()
    {
        var (_, outboundData) = MailToolResults.GetRequirements([WORK, WORK with { Id = "1b5e9c3a-7d2f-4e6b-a8c1-0f4d6e2b9a75" }], ConfidenceLevel.NONE, OutboundDataRestriction.UNRESTRICTED);

        Assert.That(outboundData.Reference, Is.EqualTo(WORK.Id), "Otherwise the chat would name another mailbox with every search.");
    }

    [Test]
    public void TheConditionsShowHowTheDatesWereRead()
    {
        var timeZone = TimeZoneInfo.CreateCustomTimeZone("AI Studio test zone", TimeSpan.FromHours(2), "AI Studio test zone", "AI Studio test zone");
        var conditions = new MailConditions(new MailFilter
        {
            ReceivedSinceUtc = new DateTimeOffset(2026, 8, 31, 22, 0, 0, TimeSpan.Zero),
            Importance = MailImportance.HIGH,
        }, "INBOX", null);

        var description = MailToolResults.DescribeConditions(conditions, timeZone);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description["received_at_or_after"]!.GetValue<string>(), Is.EqualTo("2026-09-01T00:00+02:00"), "In the time zone of the user, as the model wrote it.");
            Assert.That(description[MailToolArguments.IMPORTANCE_ARGUMENT]!.GetValue<string>(), Is.EqualTo("high"), "Named as the argument takes it.");
            Assert.That(description[MailToolArguments.FOLDER_ARGUMENT]!.GetValue<string>(), Is.EqualTo("INBOX"));
            Assert.That(description.ContainsKey(MailToolArguments.FROM_ARGUMENT), Is.False, "A condition left out is not shown.");
        }
    }

    [Test]
    public void TheConditionsShowTheSpecialFolderAsTheArgumentTakesIt()
    {
        var description = MailToolResults.DescribeConditions(new MailConditions(new MailFilter(), null, MailFolderSpecialUse.DRAFTS), TimeZoneInfo.Utc);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description[MailToolArguments.SPECIAL_FOLDER_ARGUMENT]!.GetValue<string>(), Is.EqualTo("drafts"));
            Assert.That(description.ContainsKey(MailToolArguments.FOLDER_ARGUMENT), Is.False);
        }
    }

    [TestCase(new[] { "INBOX" }, null)]
    [TestCase(new[] { "Sent Items" }, "sent")]
    [TestCase(new[] { "Drafts" }, "drafts")]
    [TestCase(new[] { "Drafts", "Sent Items" }, "sent")]
    [TestCase(new[] { "Elsewhere" }, null)]
    public void AMailAmongTheSentMailsOrTheDraftsIsMarked(string[] folderPaths, string? expected)
    {
        IReadOnlyList<MailFolderRecord> folders = [Folder("INBOX"), Folder("Sent Items", MailFolderSpecialUse.SENT), Folder("Drafts", MailFolderSpecialUse.DRAFTS)];

        Assert.That(MailToolResults.GetSpecialFolder(folderPaths, folders), Is.EqualTo(expected), "A mail in the folder of the sent mails was sent, even when a copy lies among the drafts. A folder the index does not know marks nothing.");
    }

    [Test]
    public void AMissingSpecialFolderListsTheFoldersToPickFrom()
    {
        var description = new JsonObject();
        var issues = new JsonArray();

        MailToolResults.DescribeMissingFolder(description, issues, MailFolderSpecialUse.SENT, ["INBOX", "Gesendet"], 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issues.Single()!.GetValue<string>(), Does.Contain("no folder for sent mails").And.Contain("either because the user left it out or because the server does not mark it").And.Contain("pass its path in 'folder' instead of 'special_folder'"));
            Assert.That(description["folders"]!.AsArray().Select(folder => folder!.GetValue<string>()), Is.EqualTo(new[] { "INBOX", "Gesendet" }));
        }
    }

    [Test]
    public void AMissingFolderByPathOffersNoOtherArgument()
    {
        var issues = new JsonArray();

        MailToolResults.DescribeMissingFolder(new JsonObject(), issues, null, ["INBOX", "Archive"], 120);

        Assert.That(issues.Single()!.GetValue<string>(), Does.Contain("no folder with the path given in 'folder'").And.Contain("2 of its 120 folders are listed in 'folders', those with a similar name first.").And.Contain("list_mail_folders finds the others").And.Not.Contain("special_folder"));
    }

    /// <remarks>
    /// The user said "TEST", and the model guessed where the folder lies.
    /// </remarks>
    [TestCase("TEST", new[] { "INBOX/Test", "Projekte/Testreihen", "Archive", "INBOX" })]
    [TestCase("INBOX/Projekte/Test", new[] { "INBOX/Test", "Projekte/Testreihen", "Archive", "INBOX" })]
    [TestCase("INBOX.Test", new[] { "INBOX/Test", "Projekte/Testreihen", "Archive", "INBOX" })]
    [TestCase("Travel", new[] { "Archive", "INBOX", "INBOX/Test", "Projekte/Testreihen" })]
    [TestCase("/", new[] { "Archive", "INBOX", "INBOX/Test", "Projekte/Testreihen" })]
    [TestCase(null, new[] { "Archive", "INBOX", "INBOX/Test", "Projekte/Testreihen" })]
    public void TheFoldersWithASimilarNameComeFirst(string? missingFolder, string[] expected)
    {
        IReadOnlyList<MailFolderRecord> folders = [Folder("Archive"), Folder("INBOX"), Folder("INBOX/Test"), Folder("Projekte/Testreihen")];

        Assert.That(MailToolResults.OrderBySimilarity(folders, missingFolder).Select(folder => folder.Path), Is.EqualTo(expected));
    }

    [Test]
    public void ASimilarFolderIsListedHoweverManyOthersThereAre()
    {
        var folders = Enumerable.Range(1, 349).Select(number => Folder($"INBOX/Project {number:000}")).Append(Folder("Older/Travel")).ToList();

        var listed = MailToolResults.RegisterFolderList(new(null, null, null, null, null, folders), new DataSourceMailbox { Id = "mailbox", Name = "Mailbox" }, "INBOX/Travel", new MailTexts());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(listed, Has.Count.EqualTo(MailToolResults.MAX_LISTED_FOLDERS));
            Assert.That(MailToolResults.OrderBySimilarity(folders, "INBOX/Travel").First().Path, Is.EqualTo("Older/Travel"));
        }
    }

    /// <remarks>
    /// A mail found by a passage of its attachment names that attachment, so the user knows where
    /// in the mail the answer comes from. It stays the same source as the mail itself.
    /// </remarks>
    [Test]
    public void AMailFoundByAnAttachmentNamesItInItsSource()
    {
        var receivedAtUtc = new DateTimeOffset(2026, 10, 23, 9, 0, 0, TimeSpan.Zero);
        var mail = MailToolResults.CreateSource(WORK, "mail-id", "Budget", "Anna", receivedAtUtc, TimeZoneInfo.Utc);
        var attachment = MailToolResults.CreateSource(WORK, "mail-id", "Budget", "Anna", receivedAtUtc, TimeZoneInfo.Utc, "board-report.pdf, page 3");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mail.Title, Is.EqualTo("Mail: Budget — Anna, 2026-10-23"));
            Assert.That(attachment.Title, Is.EqualTo("Mail: Budget — Anna, 2026-10-23 (board-report.pdf, page 3)"));
            Assert.That(attachment.URL, Is.EqualTo(mail.URL));
        }
    }

    [Test]
    public void SemanticSearchNeverSeesAMailbox()
    {
        Assert.That(typeof(IDataSource).IsAssignableFrom(typeof(DataSourceMailbox)), Is.False, "Semantic Search, classic RAG, and the AI operations take their data sources from DataSources, which holds only IDataSource. A mailbox has its own rules and tools.");
    }

    // Stating its definition and reading its arguments needs none of the services the tool searches with:
    private SearchMailsTool Tool() => new(this.SettingsManager, new MailboxRetrievalService(this.SettingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance), null!, null!, null!, NullLogger<SearchMailsTool>.Instance);

    private static MailFolderRecord Folder(string path, MailFolderSpecialUse specialUse = MailFolderSpecialUse.NONE) => new(path, specialUse, 1, null, null, null, null, null);

    private static JsonElement Arguments(string json) => JsonSerializer.Deserialize<JsonElement>(json);

    private static string Refusal(Action read) => Assert.Throws<ArgumentException>(read)!.Message;
}