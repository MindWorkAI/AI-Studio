using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how a selection turns into the collections which run, and those into their tools.
/// </summary>
/// <remarks>
/// Every tool selection in the app passes through this, and so do the audit of an assistant plugin
/// and its security card. Whatever it adds is therefore what the user and the audit get to see, so it
/// must neither add a tool nobody asked for nor keep adding each time it runs.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSelectionRulesTests : ToolRegistryTestBase
{
    private const string SEARCH_CONFLUENCE = ToolSelectionRules.SEARCH_CONFLUENCE_TOOL_ID;
    private const string READ_WEB_PAGE = ToolSelectionRules.READ_WEB_PAGE_TOOL_ID;
    private const string WEB_SEARCH = ToolSelectionRules.WEB_SEARCH_TOOL_ID;
    private const string SEMANTIC_SEARCH = ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID;
    private const string SEARCH_MAILS = ToolSelectionRules.SEARCH_MAILS_TOOL_ID;
    private const string READ_MAIL = ToolSelectionRules.READ_MAIL_TOOL_ID;
    private const string CHECK_MAIL_TRUST = ToolSelectionRules.CHECK_MAIL_TRUST_TOOL_ID;
    private const string COUNT_MAILS = ToolSelectionRules.COUNT_MAILS_TOOL_ID;
    private const string LIST_MAIL_FOLDERS = ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID;
    private const string MAILBOXES = ToolSelectionRules.MAILBOXES_COLLECTION_ID;
    private const string MAILBOX_CHANGES = ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID;
    private const string CREATE_TABLE = ToolSelectionRules.CREATE_TABLE_TOOL_ID;
    private const string MATHEMATICS = ToolSelectionRules.MATHEMATICS_COLLECTION_ID;
    private const string BUSINESS_MATHEMATICS = ToolSelectionRules.BUSINESS_MATHEMATICS_COLLECTION_ID;

    // A connection of a plugin, whose collection tells the model what the tools reach:
    private const string CONNECTION = "acme_hr";
    private const string CONNECTION_SEARCH = "acme_hr_search";
    private const string CONNECTION_READ = "acme_hr_read";
    private const string CONNECTION_LIST = "acme_hr_list";
    private const string CONNECTION_INSTRUCTIONS = "Use the tools of the HR database for questions about staff.";
    private const string SEARCH_INSTRUCTIONS = "Search before you read.";
    private const string READ_INSTRUCTIONS = "Read only what the search found.";
    private const string WEB_INSTRUCTIONS = "Search the web for public information.";

    private const string COLLECTION_SECTION = $"## Tool collection `{CONNECTION}`\n{CONNECTION_INSTRUCTIONS}";
    private const string SEARCH_SECTION = $"## Tool `{CONNECTION_SEARCH}`\n{SEARCH_INSTRUCTIONS}";
    private const string READ_SECTION = $"## Tool `{CONNECTION_READ}`\n{READ_INSTRUCTIONS}";
    private const string WEB_SECTION = $"## Tool `{WEB_SEARCH}`\n{WEB_INSTRUCTIONS}";

    [TestCase(SEARCH_MAILS)]
    [TestCase(READ_MAIL)]
    [TestCase(CHECK_MAIL_TRUST)]
    [TestCase(COUNT_MAILS)]
    [TestCase(LIST_MAIL_FOLDERS)]
    public void AToolOfACollectionSelectsTheWholeCollection(string toolId)
    {
        var registry = this.CreateAppRegistry();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.NormalizeSelection([toolId]), Is.EquivalentTo(new[] { MAILBOXES }), "A selection stored before the tool joined its collection selects the whole collection.");
            Assert.That(registry.ExpandSelection([toolId]), Is.EquivalentTo(new[] { SEARCH_MAILS, READ_MAIL, CHECK_MAIL_TRUST, COUNT_MAILS, LIST_MAIL_FOLDERS }), "The model sees each tool of the collection on its own.");
        }
    }

    [Test]
    public void WhoeverFindsPapersMayReadThemRightAway()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID), Is.EqualTo(new[] { ToolSelectionRules.READ_PAPER_TOOL_ID }));
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.READ_PAPER_TOOL_ID), Is.EqualTo(new[] { ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID }));
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(WEB_SEARCH), Has.None.EqualTo(ToolSelectionRules.READ_PAPER_TOOL_ID));
        }
    }

    [Test]
    public void WhoeverLooksUpAFormulaMayComputeWithItRightAway()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID), Is.EqualTo(new[] { ToolSelectionRules.CALCULATE_TOOL_ID }));
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.CALCULATE_TOOL_ID), Is.Empty, "Most calculations need no formula from the book.");
        }
    }

    [Test]
    public void BusinessMathematicsBringsTheWholeMathematicsCollectionAlong()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.CreateAppRegistry().NormalizeSelection([BUSINESS_MATHEMATICS]), Is.EquivalentTo(new[] { BUSINESS_MATHEMATICS, MATHEMATICS }), "The payment of a loan is a formula of the book, and Calculate puts the numbers in.");
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID), Is.EquivalentTo(new[] { ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID, ToolSelectionRules.CALCULATE_TOOL_ID }));
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID), Is.EquivalentTo(ToolSelectionRules.TOOLS_USING_STORED_RESULTS.Append(ToolSelectionRules.CALCULATE_TOOL_ID)), "The model looks up single payments in the stored table.");
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID), Is.EquivalentTo(ToolSelectionRules.TOOLS_USING_STORED_RESULTS.Append(ToolSelectionRules.CALCULATE_TOOL_ID)));
        }
    }

    [Test]
    public void SearchConfluenceBringsReadWebPageAlong()
    {
        Assert.That(this.CreateAppRegistry().NormalizeSelection([SEARCH_CONFLUENCE]), Is.EquivalentTo(new[] { SEARCH_CONFLUENCE, READ_WEB_PAGE }), "The search only finds pages; without Read Web Page the model could not open a single result.");
    }

    [Test]
    public void CreateTableBringsTheWholeMathematicsCollectionAlong()
    {
        var registry = this.CreateAppRegistry();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.NormalizeSelection([CREATE_TABLE]), Is.EquivalentTo(new[] { CREATE_TABLE, MATHEMATICS }), "A model works numbers out in its head otherwise, and gets them wrong.");
            Assert.That(registry.ExpandSelection([CREATE_TABLE]), Is.EquivalentTo(new[] { CREATE_TABLE, ToolSelectionRules.CALCULATE_TOOL_ID, ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID }), "A collection is selected as a whole.");
        }
    }

    [Test]
    public void ChangingMailsBringsTheToolsAlongWhichFindThem()
    {
        var registry = this.CreateAppRegistry();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.NormalizeSelection([MAILBOX_CHANGES]), Is.EquivalentTo(new[] { MAILBOX_CHANGES, MAILBOXES }), "Without a search, the model knows no mail it could change.");
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.MOVE_MAILS_TOOL_ID), Does.Contain(SEARCH_MAILS).And.Contain(LIST_MAIL_FOLDERS), "A user names a folder by its last part, and moving needs its full path.");
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.MARK_MAILS_TOOL_ID), Does.Contain(SEARCH_MAILS).And.Not.Contain(LIST_MAIL_FOLDERS));
            Assert.That(ToolSelectionRules.GetToolsLoadedAlong(ToolSelectionRules.DELETE_MAILS_TOOL_ID), Does.Contain(SEARCH_MAILS).And.Not.Contain(LIST_MAIL_FOLDERS), "The settings of the mailbox say where deleted mails go.");
        }
    }

    [Test]
    public void CheckingAMailBringsTheSearchWhichFindsIt() => Assert.That(ToolSelectionRules.GetToolsLoadedAlong(CHECK_MAIL_TRUST), Is.EqualTo(new[] { SEARCH_MAILS }));

    [TestCase(ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID)]
    [TestCase(ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID)]
    public void ChangingFoldersBringsTheToolAlongWhichFindsThem(string toolId)
    {
        Assert.That(ToolSelectionRules.GetToolsLoadedAlong(toolId), Is.EqualTo(new[] { LIST_MAIL_FOLDERS }), "Without the list, the model knows no folder, while it needs no mail.");
    }

    [TestCase(READ_WEB_PAGE)]
    [TestCase(WEB_SEARCH)]
    [TestCase(MATHEMATICS)]
    [TestCase(MAILBOXES, Description = "Letting an AI read mails does not mean letting it change them.")]
    public void OtherToolsBringNothingAlong(string toolId)
    {
        Assert.That(this.CreateAppRegistry().NormalizeSelection([toolId]), Is.EquivalentTo(new[] { toolId }), "The dependency goes one way only: the reader does not pull a search in, and nobody who computes has to write a table.");
    }

    [Test]
    public void ACompanionBringsNoFurtherToolAlong()
    {
        Assert.That(ToolSelectionRules.COMPANION_TOOL_IDS.Values.Where(ToolSelectionRules.COMPANION_TOOL_IDS.ContainsKey), Is.Empty, "A selection is normalized in one pass, which would miss the companion of a companion.");
    }

    [Test]
    public void SemanticSearchIsNeverPartOfASelection()
    {
        Assert.That(this.CreateAppRegistry().NormalizeSelection([SEMANTIC_SEARCH, WEB_SEARCH]), Is.EquivalentTo(new[] { WEB_SEARCH }), "Semantic Search offers itself from the data sources of a chat. A template or a plugin naming it would put a tool on the security card that the selection has no say over.");
    }

    [Test]
    public void AnUnknownToolStaysInTheSelection()
    {
        var registry = this.CreateAppRegistry();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.NormalizeSelection(["tool_of_a_plugin"]), Is.EquivalentTo(new[] { "tool_of_a_plugin" }), "The tool may arrive with a plugin installed later.");
            Assert.That(registry.ExpandSelection(["tool_of_a_plugin"]), Is.EquivalentTo(new[] { "tool_of_a_plugin" }));
            Assert.That(registry.IsKnown("tool_of_a_plugin"), Is.False);
            Assert.That(registry.IsKnown(MAILBOXES), Is.True, "An assistant may name a collection.");
        }
    }

    [Test]
    public void NormalizingTwiceChangesNothing()
    {
        var registry = this.CreateAppRegistry();
        var once = registry.NormalizeSelection([SEARCH_CONFLUENCE, WEB_SEARCH, READ_MAIL, CREATE_TABLE]);

        Assert.That(registry.NormalizeSelection(once), Is.EquivalentTo(once), "The selection fields normalize whatever they receive, including a selection they normalized themselves a moment ago.");
    }

    [Test]
    public void ATwiceSelectedCollectionRunsOnce()
    {
        var registry = this.CreateAppRegistry();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.NormalizeSelection([WEB_SEARCH, WEB_SEARCH]), Has.Count.EqualTo(1));
            Assert.That(registry.NormalizeSelection([MAILBOXES, SEARCH_MAILS, READ_MAIL]), Has.Count.EqualTo(1), "The collection and two of its tools are the same selection.");
        }
    }

    [Test]
    public void TheSelectionPassedInStaysUntouched()
    {
        HashSet<string> selected = [SEARCH_CONFLUENCE, READ_MAIL];
        this.CreateAppRegistry().NormalizeSelection(selected);

        Assert.That(selected, Is.EquivalentTo(new[] { SEARCH_CONFLUENCE, READ_MAIL }), "The caller's set, such as the tools of a stored chat template, must not change behind its back.");
    }

    [Test]
    public async Task TheCatalogShowsACollectionAsOneEntry()
    {
        var catalog = await this.CreateAppRegistry().GetCatalogAsync(AIStudio.Tools.Components.CHAT);
        var mailboxes = catalog.Single(item => item.Id == MAILBOXES);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(catalog.Select(item => item.Id), Is.EquivalentTo(new[] { MAILBOXES, MAILBOX_CHANGES, WEB_SEARCH, READ_WEB_PAGE, SEARCH_CONFLUENCE, CREATE_TABLE, MATHEMATICS, BUSINESS_MATHEMATICS }), "Semantic Search is nobody's to select, and the tools of a collection are one entry.");
            Assert.That(mailboxes.Tools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { SEARCH_MAILS, READ_MAIL, CHECK_MAIL_TRUST, COUNT_MAILS, LIST_MAIL_FOLDERS }), "In the order the collection lists them.");
        }
    }

    [Test]
    public async Task APreselectionNamesTheCollection()
    {
        Assert.That(await this.CreateAppRegistry().FilterSelectableToolIdsAsync(AIStudio.Tools.Components.CHAT, [COUNT_MAILS]), Is.EquivalentTo(new[] { MAILBOXES }), "A launcher naming one mail tool opens the chat with the collection selected.");
    }

    [Test]
    public void TheTokenCountCountsEveryToolOfACollection()
    {
        var counted = this.CreateAppRegistry().FilterToolIdsForProvider(ToolCapableProvider(), [MAILBOXES], OutboundDataRestriction.UNRESTRICTED);

        Assert.That(counted, Is.EquivalentTo(new[] { SEARCH_MAILS, READ_MAIL, CHECK_MAIL_TRUST, COUNT_MAILS, LIST_MAIL_FOLDERS }), "The model is offered each tool on its own, and each costs tokens.");
    }

    [Test]
    public void TheDefaultsNameTheCollection()
    {
        var registry = this.CreateAppRegistry();
        this.SettingsManager.ConfigurationData.Chat.PreselectedToolIds = [SEARCH_MAILS, SEMANTIC_SEARCH];

        Assert.That(registry.GetDefaultToolIds(AIStudio.Tools.Components.CHAT), Is.EquivalentTo(new[] { MAILBOXES }), "Defaults stored before the collection existed preselect it.");
    }

    [Test]
    public void ACollectionStatesItsInstructionsOnceAheadOfItsTools()
    {
        var registry = this.CreateConnectionRegistry(CONNECTION_INSTRUCTIONS);
        var search = registry.GetDefinition(CONNECTION_SEARCH)!;
        var read = registry.GetDefinition(CONNECTION_READ)!;
        var list = registry.GetDefinition(CONNECTION_LIST)!;
        var web = registry.GetDefinition(WEB_SEARCH)!;

        var collectionFirst = ToolSelectionRules.BuildToolPolicyPrompt([read, web, search, list]);
        var webFirst = ToolSelectionRules.BuildToolPolicyPrompt([web, list, read, search]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collectionFirst, Does.EndWith(Sections(COLLECTION_SECTION, SEARCH_SECTION, READ_SECTION, WEB_SECTION)), "The collection stands where its first tool stands, and its tools follow in the order of the collection.");
            Assert.That(webFirst, Does.EndWith(Sections(WEB_SECTION, COLLECTION_SECTION, SEARCH_SECTION, READ_SECTION)));
            Assert.That(collectionFirst.Split("## Tool collection").Length - 1, Is.EqualTo(1), "Three tools of the collection, one section for it.");
            Assert.That(ToolSelectionRules.BuildToolPolicyPrompt([list, read, search]), Is.EqualTo(ToolSelectionRules.BuildToolPolicyPrompt([search, read, list])), "The order of the collection decides, not the order of the request, which follows the translated names of the tools. Only the same text keeps the prompt cache of a provider working.");
        }
    }

    [Test]
    public void ACollectionWithoutInstructionsLeavesThePromptAsItWas()
    {
        var registry = this.CreateConnectionRegistry("   ");
        var definitions = new[] { CONNECTION_READ, WEB_SEARCH, CONNECTION_SEARCH, CONNECTION_LIST }.Select(id => registry.GetDefinition(id)!).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(definitions.Select(definition => definition.CollectionPrompt), Is.All.Null);
            Assert.That(ToolSelectionRules.BuildToolPolicyPrompt(definitions), Does.EndWith(Sections(READ_SECTION, WEB_SECTION, SEARCH_SECTION)), "Each tool stands where the request lists it, as before collections had instructions.");
        }
    }

    [Test]
    public void TheTokenCountCountsTheInstructionsOfACollection()
    {
        //
        // The token count reads the registered definitions, see ChatComponent.GetRunnableToolDefinitions.
        // Even a tool without instructions of its own brings those of its collection:
        //
        var list = this.CreateConnectionRegistry(CONNECTION_INSTRUCTIONS).GetDefinition(CONNECTION_LIST)!;
        var prepared = new ChatThread { SystemPrompt = "You are a helpful assistant." }.BuildSystemPrompt(this.SettingsManager, [list]);
        var toolInstructions = prepared.Parts.Single(part => part.Kind is SystemPromptPartKind.TOOL_INSTRUCTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prepared.Text, Does.Contain(COLLECTION_SECTION));
            Assert.That(toolInstructions.Tools, Is.EqualTo(new[] { list }), "The dialog of the system prompt names the tool as the source of the instructions.");
        }
    }

    private static string Sections(params string[] sections) => string.Join("\n\n", sections);

    /// <summary>
    /// The tools of a connection in a collection with the given instructions, and a web search outside of it.
    /// </summary>
    /// <remarks>
    /// The tools are registered in another order than the collection lists them, and the tool which
    /// lists entries has no instructions of its own.
    /// </remarks>
    private ToolRegistry CreateConnectionRegistry(string collectionInstructions) => this.CreateRegistry(
        [new TestCollection(CONNECTION, ConfidenceLevel.NONE, CONNECTION_SEARCH, CONNECTION_READ, CONNECTION_LIST) { SystemPromptInstructions = collectionInstructions }],
        new TestTool(Definition(WEB_SEARCH) with { SystemPromptInstructions = WEB_INSTRUCTIONS }),
        new TestTool(Definition(CONNECTION_LIST)),
        new TestTool(Definition(CONNECTION_READ) with { SystemPromptInstructions = READ_INSTRUCTIONS }),
        new TestTool(Definition(CONNECTION_SEARCH) with { SystemPromptInstructions = SEARCH_INSTRUCTIONS }));

    /// <summary>
    /// The tools of the app as far as selecting them goes, with the mailbox and the mathematics collections.
    /// </summary>
    private ToolRegistry CreateAppRegistry() => this.CreateRegistry(
        [new MailboxToolCollection(), new MailboxChangeToolCollection(), new MathematicsToolCollection(), new BusinessMathematicsToolCollection()],
        new TestTool(Definition(CREATE_TABLE)),
        new TestTool(Definition(ToolSelectionRules.CALCULATE_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID)),
        new TestTool(Definition(WEB_SEARCH)),
        new TestTool(Definition(READ_WEB_PAGE)),
        new TestTool(Definition(SEARCH_CONFLUENCE)),
        new TestTool(Definition(SEMANTIC_SEARCH, activation: ToolActivation.CONTEXT)),
        new TestTool(Definition(SEARCH_MAILS)),
        new TestTool(Definition(READ_MAIL)),
        new TestTool(Definition(CHECK_MAIL_TRUST)),
        new TestTool(Definition(COUNT_MAILS)),
        new TestTool(Definition(LIST_MAIL_FOLDERS)),
        new TestTool(Definition(ToolSelectionRules.MARK_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.MOVE_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.DELETE_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID)));
}