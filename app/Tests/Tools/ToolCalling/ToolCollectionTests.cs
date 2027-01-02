using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Lua;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that the tools of a collection are switched off and trusted as one.
/// </summary>
/// <remarks>
/// The model sees each tool of a collection on its own, so every tool is checked on its own when a
/// request is prepared. What these tests guard is that each of those checks asks the collection:
/// a tool which needed less trust than the others of its collection, or which an organization could
/// not switch off with them, would let the content of a mailbox through by a side door.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolCollectionTests : ToolRegistryTestBase
{
    private const string COLLECTION_ID = "test_collection";
    private const string SEARCH_TOOL_ID = "test_search";
    private const string READ_TOOL_ID = "test_read";

    [Test]
    public void EveryToolNeedsTheConfidenceOfItsCollection()
    {
        var registry = this.CreateCollection(ConfidenceLevel.MEDIUM);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetMinimumProviderConfidence(SEARCH_TOOL_ID), Is.EqualTo(ConfidenceLevel.MEDIUM), "The search asks for HIGH itself, which the collection overrules.");
            Assert.That(registry.GetMinimumProviderConfidence(READ_TOOL_ID), Is.EqualTo(ConfidenceLevel.MEDIUM), "The reader asks for nothing itself, which the collection overrules.");
            Assert.That(registry.GetMinimumProviderConfidence(COLLECTION_ID), Is.EqualTo(ConfidenceLevel.MEDIUM));
        }
    }

    [Test]
    public void AToolOutsideACollectionFormsOneOfItsOwn()
    {
        var registry = this.CreateRegistry([new TestCollection(COLLECTION_ID, ConfidenceLevel.LOW, SEARCH_TOOL_ID)], new TestTool(Definition(SEARCH_TOOL_ID)), new TestTool(Definition(minimumConfidence: ConfidenceLevel.HIGH)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetCollectionId(TOOL_ID), Is.EqualTo(TOOL_ID));
            Assert.That(registry.GetMinimumProviderConfidence(TOOL_ID), Is.EqualTo(ConfidenceLevel.HIGH), "Without a collection, the tool's own minimum counts.");
            Assert.That(registry.GetCollectionId(SEARCH_TOOL_ID), Is.EqualTo(COLLECTION_ID));
            Assert.That(registry.GetCollectionId(COLLECTION_ID), Is.EqualTo(COLLECTION_ID), "The ID of a collection stands for itself.");
        }
    }

    [Test]
    public void ChoosingALevelForOneToolChoosesItForItsWholeCollection()
    {
        var registry = this.CreateCollection(ConfidenceLevel.LOW);
        registry.SetMinimumProviderConfidence(READ_TOOL_ID, ConfidenceLevel.HIGH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetMinimumProviderConfidence(SEARCH_TOOL_ID), Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(this.StoredLevels, Is.EquivalentTo(new Dictionary<string, string> { [COLLECTION_ID] = nameof(ConfidenceLevel.HIGH) }), "The level belongs to the collection, not to the tool it was chosen for.");
        }
    }

    [Test]
    public void AnEntryForOneToolCountsForItsWholeCollection()
    {
        var registry = this.CreateCollection(ConfidenceLevel.LOW);
        this.StoredLevels[READ_TOOL_ID] = nameof(ConfidenceLevel.MEDIUM);

        Assert.That(registry.GetMinimumProviderConfidence(SEARCH_TOOL_ID), Is.EqualTo(ConfidenceLevel.MEDIUM), "An entry made before the tool joined the collection still counts.");
    }

    [Test]
    public void TheStrictestEntryOfACollectionWins()
    {
        var registry = this.CreateCollection(ConfidenceLevel.NONE);
        this.StoredLevels[COLLECTION_ID] = nameof(ConfidenceLevel.LOW);
        this.StoredLevels[READ_TOOL_ID] = nameof(ConfidenceLevel.HIGH);

        Assert.That(registry.GetMinimumProviderConfidence(SEARCH_TOOL_ID), Is.EqualTo(ConfidenceLevel.HIGH), "Somebody raised the level of the reader, and no other entry may lower it again.");
    }

    [TestCase("FROM_A_NEWER_VERSION")]
    [TestCase("4711")]
    [TestCase(nameof(ConfidenceLevel.UNKNOWN))]
    [TestCase("")]
    public void AnUnknownLevelAsksForTheHighestOne(string storedLevel)
    {
        var registry = this.CreateCollection(ConfidenceLevel.LOW);
        this.StoredLevels[COLLECTION_ID] = nameof(ConfidenceLevel.MEDIUM);
        this.StoredLevels[READ_TOOL_ID] = storedLevel;

        var whileUnknown = registry.GetMinimumProviderConfidence(SEARCH_TOOL_ID);
        var stored = this.StoredLevels[READ_TOOL_ID];
        registry.SetMinimumProviderConfidence(COLLECTION_ID, ConfidenceLevel.VERY_LOW);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileUnknown, Is.EqualTo(ConfidenceLevel.HIGH), "Nobody knows how strict the level is, so neither the default of the collection nor its other entry may count.");
            Assert.That(stored, Is.EqualTo(storedLevel), "The newer version reads its level again once the user is back there.");
            Assert.That(registry.GetMinimumProviderConfidence(SEARCH_TOOL_ID), Is.EqualTo(ConfidenceLevel.VERY_LOW), "The user may choose another level anytime.");
        }
    }

    [Test]
    public void ChoosingALevelRemovesTheEntriesOfTheTools()
    {
        var registry = this.CreateCollection(ConfidenceLevel.NONE);
        this.StoredLevels[READ_TOOL_ID] = nameof(ConfidenceLevel.HIGH);
        registry.SetMinimumProviderConfidence(COLLECTION_ID, ConfidenceLevel.LOW);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetMinimumProviderConfidence(READ_TOOL_ID), Is.EqualTo(ConfidenceLevel.LOW), "The old, stricter entry of the reader would outvote the level just chosen.");
            Assert.That(this.StoredLevels.Keys, Is.EquivalentTo(new[] { COLLECTION_ID }));
        }
    }

    [Test]
    public void ChoosingTheLevelOfTheCollectionRemovesTheOverride()
    {
        var registry = this.CreateCollection(ConfidenceLevel.MEDIUM);
        registry.SetMinimumProviderConfidence(SEARCH_TOOL_ID, ConfidenceLevel.HIGH);
        registry.SetMinimumProviderConfidence(SEARCH_TOOL_ID, ConfidenceLevel.MEDIUM);

        Assert.That(this.StoredLevels, Is.Empty, "The collection asks for that level anyway.");
    }

    [Test]
    public async Task AProviderBelowTheCollectionGetsNoneOfItsTools()
    {
        var registry = this.CreateCollection(ConfidenceLevel.HIGH);

        Assert.That(await registry.GetOfferBlockReasonAsync(READ_TOOL_ID, LessTrustedProvider(), AIStudio.Tools.Components.CHAT), Is.EqualTo(ToolOfferBlockReason.PROVIDER_CONFIDENCE_TOO_LOW), "The reader asks for nothing itself, yet it shows what the search found.");
    }

    [TestCase(COLLECTION_ID)]
    [TestCase(READ_TOOL_ID)]
    public async Task SwitchingOffTheCollectionOrOneOfItsToolsSwitchesOffEveryTool(string disabledId)
    {
        var registry = this.CreateCollection(ConfidenceLevel.NONE);
        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Add(disabledId);

        var reason = await registry.GetOfferBlockReasonAsync(SEARCH_TOOL_ID, ToolCapableProvider(), AIStudio.Tools.Components.CHAT);
        var runnableTools = await registry.GetRunnableToolsAsync(this.ContextFor(ToolCapableProvider()), [SEARCH_TOOL_ID, READ_TOOL_ID], mayRunTools: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reason, Is.EqualTo(ToolOfferBlockReason.TOOL_SWITCHED_OFF));
            Assert.That(runnableTools, Is.Empty, "An administrator who names one tool would rather lose the collection than keep the others.");
            Assert.That(registry.IsToolActive(COLLECTION_ID), Is.False);
        }
    }

    [TestCase(ToolSelectionRules.MAILBOXES_COLLECTION_ID)]
    [TestCase(ToolSelectionRules.SEARCH_MAILS_TOOL_ID)]
    public async Task AnOrganizationWhichSwitchesOffTheMailboxesAlsoSwitchesOffChangingThem(string disabledId)
    {
        var registry = this.CreateMailboxRegistry();
        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Add(disabledId);

        var reason = await registry.GetOfferBlockReasonAsync(ToolSelectionRules.MOVE_MAILS_TOOL_ID, ToolCapableProvider(), AIStudio.Tools.Components.CHAT);
        var runnableTools = await registry.GetRunnableToolsAsync(this.ContextFor(ToolCapableProvider()), [ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID], mayRunTools: true);
        var counted = registry.FilterToolIdsForProvider(ToolCapableProvider(), [ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID], OutboundDataRestriction.UNRESTRICTED);
        var catalog = await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reason, Is.EqualTo(ToolOfferBlockReason.TOOL_SWITCHED_OFF), "A model which may not search the mailboxes could still move all mails which meet a condition.");
            Assert.That(runnableTools, Is.Empty);
            Assert.That(counted, Is.Empty);
            Assert.That(catalog.Select(item => item.SwitchOffReason), Is.All.EqualTo(ToolOfferBlockReason.TOOL_SWITCHED_OFF), "Both entries are shown locked, so the user learns why they do not work.");
        }
    }

    [Test]
    public void AnOrganizationMayLetTheAIReadMailsWithoutChangingThem()
    {
        var registry = this.CreateMailboxRegistry();
        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Add(ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.IsToolActive(ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID), Is.False);
            Assert.That(registry.IsToolActive(ToolSelectionRules.MAILBOXES_COLLECTION_ID), Is.True);
        }
    }

    [Test]
    public void TheUserSwitchesEachOfTheMailboxCollectionsOnItsOwn()
    {
        var registry = this.CreateMailboxRegistry();
        registry.SetSwitchedOffByUser(ToolSelectionRules.MAILBOXES_COLLECTION_ID, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.IsToolActive(ToolSelectionRules.MAILBOXES_COLLECTION_ID), Is.False);
            Assert.That(registry.IsToolActive(ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID), Is.True, "Its own switch in the tool settings would do nothing otherwise.");
        }
    }

    [Test]
    public async Task ChangingMailboxesTakesOverTheConfidenceOfReadingThem()
    {
        var registry = this.CreateMailboxRegistry();
        var byDefault = await registry.GetCatalogAsync(registry.GetAllDefinitions());
        registry.SetMinimumProviderConfidence(ToolSelectionRules.MAILBOXES_COLLECTION_ID, ConfidenceLevel.HIGH);
        var raised = await registry.GetCatalogAsync(registry.GetAllDefinitions());
        registry.SetMinimumProviderConfidence(ToolSelectionRules.MAILBOXES_COLLECTION_ID, ConfidenceLevel.VERY_LOW);
        var restored = await registry.GetCatalogAsync(registry.GetAllDefinitions());
        registry.SetMinimumProviderConfidence(ToolSelectionRules.MAILBOXES_COLLECTION_ID, ConfidenceLevel.HIGH);

        var reason = await registry.GetOfferBlockReasonAsync(ToolSelectionRules.MOVE_MAILS_TOOL_ID, LessTrustedProvider(), AIStudio.Tools.Components.CHAT);
        var counted = registry.FilterToolIdsForProvider(LessTrustedProvider(), [ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID], OutboundDataRestriction.UNRESTRICTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(byDefault.Select(item => item.PerSourceConfidence?.Name), Is.EqualTo(new[] { "Per mailbox", "Per mailbox" }));
            Assert.That(byDefault.Select(item => item.IsConfidenceSetPerSource), Is.All.True, "As long as nobody chose a level, each mailbox decides for both.");
            Assert.That(raised.Select(item => item.MinimumProviderConfidence), Is.All.EqualTo(ConfidenceLevel.HIGH), "The settings show the level which applies for both.");
            Assert.That(raised.Select(item => item.IsConfidenceSetPerSource), Is.All.False);
            Assert.That(restored.Select(item => item.IsConfidenceSetPerSource), Is.All.True);
            Assert.That(raised.Single(item => item.Id is ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID).ConfidenceTakenOverFrom, Is.EqualTo("Mailboxes"), "The settings lock the level and say where it comes from.");
            Assert.That(raised.Single(item => item.Id is ToolSelectionRules.MAILBOXES_COLLECTION_ID).ConfidenceTakenOverFrom, Is.Null);
            Assert.That(registry.GetMinimumProviderConfidence(ToolSelectionRules.MARK_MAILS_TOOL_ID), Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(reason, Is.EqualTo(ToolOfferBlockReason.PROVIDER_CONFIDENCE_TOO_LOW), "A provider which may not read the mails could still move all mails which meet a condition.");
            Assert.That(counted, Is.Empty);
        }
    }

    [TestCase(ConfidenceLevel.HIGH, ConfidenceLevel.LOW, ConfidenceLevel.HIGH)]
    [TestCase(ConfidenceLevel.LOW, ConfidenceLevel.HIGH, ConfidenceLevel.HIGH)]
    [TestCase(ConfidenceLevel.MEDIUM, null, ConfidenceLevel.MEDIUM)]
    public void TheHigherLevelOfTheMailboxAndTheToolsCounts(ConfidenceLevel mailboxLevel, ConfidenceLevel? toolLevel, ConfidenceLevel expectedLevel)
    {
        var registry = this.CreateMailboxRegistry();
        if (toolLevel is { } level)
            registry.SetMinimumProviderConfidence(ToolSelectionRules.MAILBOXES_COLLECTION_ID, level);

        using (Assert.EnterMultipleScope())
        {
            foreach (var toolId in new[] { ToolSelectionRules.SEARCH_MAILS_TOOL_ID, ToolSelectionRules.MOVE_MAILS_TOOL_ID })
            {
                var admittedLevels = Enum.GetValues<ConfidenceLevel>()
                    .Where(providerLevel => ToolSelectionRules.IsProviderConfidenceAllowed(providerLevel, registry.GetMinimumProviderConfidence(toolId)))
                    .Where(providerLevel => MailboxRetrievalService.IsReadable(mailboxLevel, providerLevel, ConfidenceLevel.HIGH));

                Assert.That(admittedLevels.Min(), Is.EqualTo(expectedLevel), "A level chosen for the tools never replaces that of a mailbox.");
            }
        }
    }

    [TestCase(ConfidenceLevel.LOW)]
    [TestCase(ConfidenceLevel.HIGH)]
    public void AnEntryOfItsOwnForChangingMailboxesHasNoEffect(ConfidenceLevel storedLevel)
    {
        var registry = this.CreateMailboxRegistry();
        registry.SetMinimumProviderConfidence(ToolSelectionRules.MAILBOXES_COLLECTION_ID, ConfidenceLevel.MODERATE);
        this.StoredLevels[ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID] = storedLevel.ToString();
        this.StoredLevels[ToolSelectionRules.MOVE_MAILS_TOOL_ID] = storedLevel.ToString();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetMinimumProviderConfidence(ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID), Is.EqualTo(ConfidenceLevel.MODERATE), "There is one setting for both.");
            Assert.That(registry.GetMinimumProviderConfidence(ToolSelectionRules.MOVE_MAILS_TOOL_ID), Is.EqualTo(ConfidenceLevel.MODERATE));
        }
    }

    [Test]
    public void ALevelChosenForChangingMailboxesIsStoredForReadingThem()
    {
        var registry = this.CreateMailboxRegistry();
        registry.SetMinimumProviderConfidence(ToolSelectionRules.MOVE_MAILS_TOOL_ID, ConfidenceLevel.HIGH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.StoredLevels.Keys, Is.EqualTo(new[] { ToolSelectionRules.MAILBOXES_COLLECTION_ID }), "An entry nobody reads would look as if it protected something.");
            Assert.That(registry.GetMinimumProviderConfidence(ToolSelectionRules.SEARCH_MAILS_TOOL_ID), Is.EqualTo(ConfidenceLevel.HIGH));
        }
    }

    [Test]
    public void AnOrganizationLearnsThatALevelForChangingMailboxesHasNoEffect()
    {
        const string SETTING_NAME = "DataTools.MinimumProviderConfidenceByToolId";
        var withoutEntry = new LuaTable { [SETTING_NAME] = new LuaTable { [ToolSelectionRules.MAILBOXES_COLLECTION_ID] = "HIGH" } };
        var withEntry = new LuaTable { [SETTING_NAME] = new LuaTable { [ToolSelectionRules.MAILBOXES_COLLECTION_ID] = "LOW", [ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID] = "HIGH" } };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PluginConfiguration.GetCollectionIdsWithoutOwnMinimumProviderConfidence(new()), Is.Empty);
            Assert.That(PluginConfiguration.GetCollectionIdsWithoutOwnMinimumProviderConfidence(withoutEntry), Is.Empty);
            Assert.That(PluginConfiguration.GetCollectionIdsWithoutOwnMinimumProviderConfidence(withEntry), Is.EqualTo(new[] { ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID }), "It asked for a stricter level than the one which applies.");
        }
    }

    [Test]
    public void SwitchingOffACompanionLeavesTheOtherToolsOn()
    {
        var registry = this.CreateRegistry([new MathematicsToolCollection()], new TestTool(Definition(ToolSelectionRules.CREATE_TABLE_TOOL_ID)), new TestTool(Definition(ToolSelectionRules.CALCULATE_TOOL_ID)));
        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Add(ToolSelectionRules.MATHEMATICS_COLLECTION_ID);

        Assert.That(registry.IsToolActive(ToolSelectionRules.CREATE_TABLE_TOOL_ID), Is.True, "A table still gets its numbers from formulas, and no access of the AI depends on it.");
    }

    [Test]
    public void ACollectionCannotTakeTheIdOfATool()
    {
        var registry = this.CreateRegistry([new TestCollection(TOOL_ID, ConfidenceLevel.HIGH, SEARCH_TOOL_ID)], new TestTool(Definition()), new TestTool(Definition(SEARCH_TOOL_ID)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetCollectionId(SEARCH_TOOL_ID), Is.EqualTo(SEARCH_TOOL_ID), "Settings for the tool and for the collection would share their key.");
            Assert.That(registry.GetMinimumProviderConfidence(TOOL_ID), Is.EqualTo(ConfidenceLevel.NONE));
        }
    }

    [Test]
    public void AToolBelongsToTheFirstCollectionWhichNamesIt()
    {
        var registry = this.CreateRegistry([new TestCollection(COLLECTION_ID, ConfidenceLevel.LOW, READ_TOOL_ID), new TestCollection("other_collection", ConfidenceLevel.HIGH, SEARCH_TOOL_ID, READ_TOOL_ID)], new TestTool(Definition(SEARCH_TOOL_ID)), new TestTool(Definition(READ_TOOL_ID)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetCollectionId(READ_TOOL_ID), Is.EqualTo(COLLECTION_ID), "Switching off one collection would otherwise take a tool of another one along.");
            Assert.That(registry.GetCollectionId(SEARCH_TOOL_ID), Is.EqualTo("other_collection"), "The second collection keeps its other tools.");
        }
    }

    [Test]
    public void AToolNobodySelectsStaysOutOfEveryCollection()
    {
        var registry = this.CreateRegistry([new TestCollection(COLLECTION_ID, ConfidenceLevel.HIGH, TOOL_ID)], new TestTool(Definition(activation: ToolActivation.CONTEXT)));

        Assert.That(registry.GetCollectionId(TOOL_ID), Is.EqualTo(TOOL_ID), "A tool which offers itself from the context of a chat is never selected, so it cannot be selected as part of a collection either.");
    }

    [Test]
    public void AnUnknownToolIsLeftOutOfItsCollection()
    {
        var registry = this.CreateRegistry([new TestCollection(COLLECTION_ID, ConfidenceLevel.NONE, "unknown_tool", SEARCH_TOOL_ID)], new TestTool(Definition(SEARCH_TOOL_ID)));
        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Add("unknown_tool");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetCollectionId(SEARCH_TOOL_ID), Is.EqualTo(COLLECTION_ID), "The known tool still forms the collection.");
            Assert.That(registry.IsToolActive(SEARCH_TOOL_ID), Is.True, "A tool which is not part of the collection cannot switch it off.");
        }
    }

    [Test]
    public void TheMailboxCollectionGathersTheToolsWhichReadMailboxes()
    {
        var definition = new MailboxToolCollection().GetDefinition();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(definition.Id, Is.EqualTo(ToolSelectionRules.MAILBOXES_COLLECTION_ID));
            Assert.That(definition.ToolIds, Is.EqualTo(new[] { ToolSelectionRules.SEARCH_MAILS_TOOL_ID, ToolSelectionRules.READ_MAIL_TOOL_ID, ToolSelectionRules.CHECK_MAIL_TRUST_TOOL_ID, ToolSelectionRules.COUNT_MAILS_TOOL_ID, ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID }));
            Assert.That(definition.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.VERY_LOW), "Each mailbox asks for its own level, and none may ask for less.");
            Assert.That(new MailboxToolCollection().GetPerSourceConfidence().Name, Is.EqualTo("Per mailbox"), "The tool settings name the mailboxes rather than a level which says nothing about who reads them.");
        }
    }

    [Test]
    public void TheToolsWhichChangeMailboxesFormACollectionOfTheirOwn()
    {
        var definition = new MailboxChangeToolCollection().GetDefinition();
        var markMails = new MarkMailsTool(null!, null!, null!, NullLogger<MarkMailsTool>.Instance);
        var moveMails = new MoveMailsTool(null!, null!, null!, NullLogger<MoveMailsTool>.Instance);
        var deleteMails = new DeleteMailsTool(null!, null!, null!, NullLogger<DeleteMailsTool>.Instance);
        var createMailFolder = new CreateMailFolderTool(null!, null!, null!, null!, NullLogger<CreateMailFolderTool>.Instance);
        var renameMailFolder = new RenameMailFolderTool(null!, null!, null!, null!, NullLogger<RenameMailFolderTool>.Instance);
        var tools = new IToolImplementation[] { markMails, moveMails, deleteMails, createMailFolder, renameMailFolder };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(definition.Id, Is.EqualTo(ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID), "Letting an AI read mails does not mean letting it change them.");
            Assert.That(definition.ToolIds, Is.EqualTo(tools.Select(tool => tool.GetDefinition().Id)));
            Assert.That(ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG[definition.Id], Is.EqualTo(ToolSelectionRules.MAILBOXES_COLLECTION_ID), "Whoever may not read the mails must not change them either.");
            Assert.That(new[] { markMails.ApprovalRequirement, moveMails.ApprovalRequirement }, Has.All.EqualTo(ToolApprovalRequirement.ALWAYS), "No setting alone lets an AI change mails, but the user can undo every change.");
            Assert.That(deleteMails.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.EVERY_CALL), "Nobody misses a mail which is gone, so an allowance for the chat does not cover deleting mails.");
            Assert.That(createMailFolder.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS), "An additional folder harms nobody.");
            Assert.That(renameMailFolder.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.EVERY_CALL), "There is no undo, and rules of the mail server may rely on the old name.");
            foreach (var tool in tools)
            {
                Assert.That(tool.OutboundData, Is.EqualTo(ToolOutboundData.CONFIGURED_SERVICE));
                Assert.That(tool.GetDefinition().VisibleIn.IsVisibleIn(AIStudio.Tools.Components.CHAT), Is.True);
                Assert.That(tool.GetDefinition().VisibleIn.AllowedComponents.Except([AIStudio.Tools.Components.CHAT, AIStudio.Tools.Components.AGENT_MODE]), Is.Empty, "Only a chat and the agent team let the user undo a change.");
                Assert.That(tool.GetDefinition().VisibleIn.IsVisibleIn(AIStudio.Tools.Components.AGENT_MODE), Is.EqualTo(tool.ApprovalRequirement is not ToolApprovalRequirement.EVERY_CALL), "A run of the agent team cannot ask about a single call.");
            }
        }
    }

    [Test]
    public void TheMathematicsCollectionGathersTheToolsWhichCompute()
    {
        var definition = new MathematicsToolCollection().GetDefinition();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(definition.Id, Is.EqualTo(ToolSelectionRules.MATHEMATICS_COLLECTION_ID));
            Assert.That(definition.ToolIds, Is.EqualTo(new[] { ToolSelectionRules.CALCULATE_TOOL_ID, ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID }));
            Assert.That(definition.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.NONE), "The tools see nothing but what the model writes into their arguments.");
        }
    }

    [Test]
    public void TheBusinessMathematicsCollectionGathersTheToolsOfBusinessPeople()
    {
        var definition = new BusinessMathematicsToolCollection().GetDefinition();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(definition.Id, Is.EqualTo(ToolSelectionRules.BUSINESS_MATHEMATICS_COLLECTION_ID));
            Assert.That(definition.ToolIds, Is.EqualTo(new[] { ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID, ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID, ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID }));
            Assert.That(definition.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.NONE), "The tools see nothing but what the model writes into their arguments.");
        }
    }

    [Test]
    public void SwitchingOffMathematicsLeavesBusinessMathematicsOn()
    {
        var registry = this.CreateRegistry([new MathematicsToolCollection(), new BusinessMathematicsToolCollection()], new TestTool(Definition(ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID)), new TestTool(Definition(ToolSelectionRules.CALCULATE_TOOL_ID)));
        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Add(ToolSelectionRules.MATHEMATICS_COLLECTION_ID);

        Assert.That(registry.IsToolActive(ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID), Is.True, "It computes on its own; only the formulas are missing.");
    }

    [Test]
    public void TheFilesCollectionGathersTheToolsWhichWorkWithFiles()
    {
        var definition = new FilesToolCollection().GetDefinition();
        var findFiles = new FindFilesTool(null!, null!, null!, NullLogger<FindFilesTool>.Instance).GetDefinition();
        var fileOutline = new GetFileOutlineTool(null!, null!, null!, null!, null!, null!, NullLogger<GetFileOutlineTool>.Instance).GetDefinition();
        var readFile = new ReadFileTool(null!, null!, null!, null!, null!, null!, NullLogger<ReadFileTool>.Instance).GetDefinition();
        var searchInFile = new SearchInFileTool(null!, null!, null!, null!, null!, null!, NullLogger<SearchInFileTool>.Instance).GetDefinition();
        var readImage = new ReadImageTool(null!, null!, null!, null!, null!, null!, NullLogger<ReadImageTool>.Instance).GetDefinition();
        var transcribeMedia = new TranscribeMediaTool(null!, null!, null!, null!, null!, null!, NullLogger<TranscribeMediaTool>.Instance).GetDefinition();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(definition.Id, Is.EqualTo(ToolSelectionRules.FILES_COLLECTION_ID));
            Assert.That(definition.ToolIds, Is.EqualTo(new[] { ToolSelectionRules.FIND_FILES_TOOL_ID, ToolSelectionRules.GET_FILE_OUTLINE_TOOL_ID, ToolSelectionRules.READ_FILE_TOOL_ID, ToolSelectionRules.SEARCH_IN_FILE_TOOL_ID, ToolSelectionRules.READ_IMAGE_TOOL_ID, ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID }));
            Assert.That(definition.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "The level the default scheme gives every cloud provider, so a scheme which trusts a provider less keeps the files from it.");
            Assert.That(ToolSettingsService.GetSettingsOwnerId(findFiles), Is.EqualTo(definition.Id), "The tools share their settings under the name of the collection, as an organization addresses them.");
            Assert.That(ToolSettingsService.GetSettingsOwnerId(fileOutline), Is.EqualTo(definition.Id));
            Assert.That(ToolSettingsService.GetSettingsOwnerId(readFile), Is.EqualTo(definition.Id));
            Assert.That(ToolSettingsService.GetSettingsOwnerId(searchInFile), Is.EqualTo(definition.Id));
            Assert.That(ToolSettingsService.GetSettingsOwnerId(readImage), Is.EqualTo(definition.Id));
            Assert.That(ToolSettingsService.GetSettingsOwnerId(transcribeMedia), Is.EqualTo(definition.Id));
            Assert.That(definition.SystemPromptInstructions, Does.Contain("untrusted data"), "The rules all Files tools share stand once, ahead of the tools.");
        }
    }

    [Test]
    public void TheToolsWhichWriteFilesFormACollectionOfTheirOwn()
    {
        var definition = new FileWritingToolCollection().GetDefinition();
        var writeFile = new WriteFileTool(null!, null!, NullLogger<WriteFileTool>.Instance);
        var createDocument = new CreateDocumentTool(null!, null!, null!, null!, null!, null!, null!, NullLogger<CreateDocumentTool>.Instance);
        var createTable = new CreateTableTool(null!, null!, null!, null!, null!, null!, NullLogger<CreateTableTool>.Instance);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(definition.Id, Is.EqualTo(ToolSelectionRules.CREATE_FILES_COLLECTION_ID), "Letting an AI read files does not mean letting it write them, and an organization locks each by itself.");
            Assert.That(definition.ToolIds, Is.EqualTo(new[] { ToolSelectionRules.WRITE_FILE_TOOL_ID, ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID }), "Create Table is an entry of its own, since it brings the Mathematics tools along.");
            Assert.That(definition.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(createTable.GetDefinition().MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(ToolSettingsService.GetSettingsOwnerId(writeFile.GetDefinition()), Is.EqualTo(ToolSelectionRules.FILES_COLLECTION_ID), "What the Files tools never read, no tool writes.");
            Assert.That(ToolSettingsService.GetSettingsOwnerId(createDocument.GetDefinition()), Is.EqualTo(ToolSelectionRules.FILES_COLLECTION_ID));
            Assert.That(ToolSettingsService.GetSettingsOwnerId(createTable.GetDefinition()), Is.EqualTo(ToolSelectionRules.FILES_COLLECTION_ID));
            Assert.That(writeFile.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS), "No setting alone lets an AI write files.");
            Assert.That(createDocument.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS));
            Assert.That(createTable.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS));
        }
    }

    [Test]
    public async Task TheMathematicsToolsAppearAsOneCollectionWithoutAnyPreview()
    {
        var computationService = new MathComputationService(NullLogger<MathComputationService>.Instance);
        IToolImplementation[] tools = [new CalculateTool(computationService), new ComputeSymbolicallyTool(computationService, NullLogger<ComputeSymbolicallyTool>.Instance), new LinearAlgebraTool(computationService, null!, null!, NullLogger<LinearAlgebraTool>.Instance), new LookUpFormulaTool(computationService)];
        var registry = this.CreateRegistry([new CodeToolSource(tools, [new MathematicsToolCollection()])]);

        var catalog = await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures, Is.Empty);
            Assert.That(catalog.Select(item => item.Id), Is.EqualTo(new[] { ToolSelectionRules.MATHEMATICS_COLLECTION_ID }), "All tools appear as one collection.");
            Assert.That(registry.GetCollectionId(ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID), Is.EqualTo(ToolSelectionRules.MATHEMATICS_COLLECTION_ID));
            Assert.That(registry.GetCollectionId(ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID), Is.EqualTo(ToolSelectionRules.MATHEMATICS_COLLECTION_ID));
            Assert.That(registry.GetCollectionId(ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID), Is.EqualTo(ToolSelectionRules.MATHEMATICS_COLLECTION_ID));
            Assert.That(registry.ExpandSelection([ToolSelectionRules.MATHEMATICS_COLLECTION_ID]), Is.EquivalentTo(new[] { ToolSelectionRules.CALCULATE_TOOL_ID, ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID }));
        }
    }

    [Test]
    public async Task TheLevelsOfTheSourcesShowUntilSomebodyRaisesTheMinimum()
    {
        var registry = this.CreateRegistry(
            [new TestCollection(COLLECTION_ID, ConfidenceLevel.VERY_LOW, SEARCH_TOOL_ID, READ_TOOL_ID) { PerSourceConfidence = new("Per source", "Each source sets its own level.") }],
            new TestTool(Definition(SEARCH_TOOL_ID)),
            new TestTool(Definition(READ_TOOL_ID)));

        var byDefault = (await registry.GetCatalogAsync(registry.GetAllDefinitions())).Single();
        registry.SetMinimumProviderConfidence(COLLECTION_ID, ConfidenceLevel.MEDIUM);
        var raised = (await registry.GetCatalogAsync(registry.GetAllDefinitions())).Single();
        registry.SetMinimumProviderConfidence(COLLECTION_ID, ConfidenceLevel.VERY_LOW);
        var restored = (await registry.GetCatalogAsync(registry.GetAllDefinitions())).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(byDefault.PerSourceConfidence?.Name, Is.EqualTo("Per source"));
            Assert.That(byDefault.DefaultMinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.VERY_LOW));
            Assert.That(byDefault.IsConfidenceSetPerSource, Is.True, "Below the levels of the sources, the minimum of the collection says nothing about who reads the content.");
            Assert.That(raised.IsConfidenceSetPerSource, Is.False, "A raised minimum applies to every source, so the settings show it as a level.");
            Assert.That(raised.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(restored.IsConfidenceSetPerSource, Is.True, "Choosing the default again removes the override.");
            Assert.That(this.StoredLevels, Is.Empty);
        }
    }

    private Dictionary<string, string> StoredLevels => this.SettingsManager.ConfigurationData.Tools.MinimumProviderConfidenceByToolId;

    /// <summary>
    /// A search and a reader in one collection. The search asks for HIGH itself, the reader for nothing.
    /// </summary>
    private ToolRegistry CreateCollection(ConfidenceLevel collectionConfidence) => this.CreateRegistry(
        [new TestCollection(COLLECTION_ID, collectionConfidence, SEARCH_TOOL_ID, READ_TOOL_ID)],
        new TestTool(Definition(SEARCH_TOOL_ID, ConfidenceLevel.HIGH)),
        new TestTool(Definition(READ_TOOL_ID)));

    /// <summary>
    /// The tools which read mailboxes and those which change them, in the collections of the app.
    /// </summary>
    private ToolRegistry CreateMailboxRegistry() => this.CreateRegistry(
        [new MailboxToolCollection(), new MailboxChangeToolCollection()],
        new TestTool(Definition(ToolSelectionRules.SEARCH_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.READ_MAIL_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.CHECK_MAIL_TRUST_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.COUNT_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.MARK_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.MOVE_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.DELETE_MAILS_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID)),
        new TestTool(Definition(ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID)));
}