using System.Collections.ObjectModel;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

using Lua;
using Lua.Standard;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks who decides whether a tool collection requires confirmation: the organization, the user, or the default.
/// </summary>
/// <remarks>
/// Whether a search of the web or of the mailboxes sends anything to strangers depends on where an organization
/// stands, so the user and the organization decide it per collection. A collection whose need goes to the wrong side
/// either sends what the model wrote without asking, or asks for every call of a tool nobody worries about. The lock of
/// an organization holds only for the collections it names, so that everything else stays with the user.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolApprovalNeedTests : ToolRegistryTestBase
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("9c3f5a71-2e48-4d6b-b0a9-7f1e86c4d253");

    private const string WEB_COLLECTION = "test_web";
    private const string SEARCH_TOOL_ID = "test_web_search";
    private const string READ_TOOL_ID = "test_web_read";
    private const string MAILBOX_TOOL_ID = "test_mailboxes";

    [TearDown]
    public void ReleaseWhatThePluginTookOver()
    {
        // The managed state of a setting outlives this fixture, so we release what the plugin took over:
        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());
    }

    [Test]
    public void WithoutAChoiceTheDefaultFollowsWhereTheArgumentsGo()
    {
        var registry = this.CreateTools();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID), Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.NOT_REQUIRED, ToolApprovalNeedSource.DEFAULT)), "The mailboxes send their queries only to the servers the user set up.");
            Assert.That(registry.GetApprovalNeedResolution(READ_TOOL_ID), Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.REQUIRED, ToolApprovalNeedSource.DEFAULT)), "The search in the same collection sends what the model wrote to a search engine.");
            Assert.That(registry.GetApprovalNeedResolution(WEB_COLLECTION).IsLocked, Is.False);
            Assert.That(registry.GetDecidedApprovalNeeds(), Is.Empty, "Nobody decided anything, so every tool keeps its own default.");
        }
    }

    [Test]
    public void AChoiceOfTheUserHoldsForTheWholeCollection()
    {
        var registry = this.CreateTools();
        registry.SetApprovalNeed(READ_TOOL_ID, ToolApprovalNeed.NOT_REQUIRED);

        var policy = ToolApprovalPolicy.From(this.SettingsManager, registry);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.UserTable, Is.EqualTo(new Dictionary<string, string> { [WEB_COLLECTION] = nameof(ToolApprovalNeed.NOT_REQUIRED) }), "Stored under the collection, whichever of its tools the user chose it for.");
            Assert.That(registry.GetApprovalNeedResolution(SEARCH_TOOL_ID), Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.NOT_REQUIRED, ToolApprovalNeedSource.USER)));
            Assert.That(policy.NeedByCollectionId, Is.EqualTo(new Dictionary<string, ToolApprovalNeed> { [WEB_COLLECTION] = ToolApprovalNeed.NOT_REQUIRED }), "Every request carries what the user decided.");
            Assert.That(ToolApprovalRules.MayRequireApproval(policy, SEARCH_TOOL_ID, SearchTool()), Is.False, "The user trusts the web search, so nothing asks for it.");
        }
    }

    [Test]
    public void AChoiceEqualToWhatAppliesAnywayIsNotStored()
    {
        var registry = this.CreateTools();
        this.UserTable[SEARCH_TOOL_ID] = nameof(ToolApprovalNeed.NOT_REQUIRED);
        var chosenForATool = registry.GetApprovalNeedResolution(WEB_COLLECTION);

        registry.SetApprovalNeed(WEB_COLLECTION, ToolApprovalNeed.REQUIRED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chosenForATool, Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.NOT_REQUIRED, ToolApprovalNeedSource.USER)), "An entry under the ID of a tool counts for its collection.");
            Assert.That(this.UserTable, Is.Empty, "Back at the default, nothing is stored, so that a later preset of the organization reaches the collection.");
            Assert.That(registry.GetApprovalNeedResolution(WEB_COLLECTION).Source, Is.EqualTo(ToolApprovalNeedSource.DEFAULT));
        }
    }

    [Test]
    public async Task AnOrganizationFixesOnlyTheCollectionsItNames()
    {
        var registry = this.CreateTools();
        await ApplyPluginAsync($"""SETTINGS["DataTools.ToolApprovalByToolId"] = {"{"} ["{MAILBOX_TOOL_ID}"] = "REQUIRED" {"}"}""");

        registry.SetApprovalNeed(MAILBOX_TOOL_ID, ToolApprovalNeed.NOT_REQUIRED);
        registry.SetApprovalNeed(WEB_COLLECTION, ToolApprovalNeed.NOT_REQUIRED);

        var mailboxes = registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailboxes, Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.REQUIRED, ToolApprovalNeedSource.ORGANIZATION)), "The mailboxes live with a provider in the cloud, so the organization wants every search of them confirmed.");
            Assert.That(mailboxes.IsLocked, Is.True);
            Assert.That(registry.GetApprovalNeedResolution(SEARCH_TOOL_ID), Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.NOT_REQUIRED, ToolApprovalNeedSource.USER)), "The organization said nothing about the web, so the user decides.");
            Assert.That(this.UserTable, Does.Not.ContainKey(MAILBOX_TOOL_ID), "A fixed collection keeps no choice of the user.");
        }
    }

    [Test]
    public async Task AnOrganizationMayPresetWhatTheUserDecides()
    {
        var registry = this.CreateTools();
        await ApplyPluginAsync($"""
                                     SETTINGS["DataTools.ToolApprovalByToolId"] = {"{"} ["{MAILBOX_TOOL_ID}"] = "REQUIRED" {"}"}
                                     SETTINGS["DataTools.ToolApprovalByToolId.AllowUserOverride"] = true
                                     """);

        var preset = registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID);
        registry.SetApprovalNeed(MAILBOX_TOOL_ID, ToolApprovalNeed.NOT_REQUIRED);
        var chosen = registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID);
        registry.SetApprovalNeed(MAILBOX_TOOL_ID, ToolApprovalNeed.REQUIRED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preset, Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.REQUIRED, ToolApprovalNeedSource.ORGANIZATION_DEFAULT)));
            Assert.That(preset.IsLocked, Is.False);
            Assert.That(chosen, Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.NOT_REQUIRED, ToolApprovalNeedSource.USER)), "The user may change a preset.");
            Assert.That(this.UserTable, Is.Empty, "Back at the preset, nothing is stored.");
            Assert.That(registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID).Source, Is.EqualTo(ToolApprovalNeedSource.ORGANIZATION_DEFAULT));
        }
    }

    [Test]
    public async Task OnceTheOrganizationLeavesTheChoiceOfTheUserCountsAgain()
    {
        var registry = this.CreateTools();
        registry.SetApprovalNeed(MAILBOX_TOOL_ID, ToolApprovalNeed.REQUIRED);
        await ApplyPluginAsync($"""SETTINGS["DataTools.ToolApprovalByToolId"] = {"{"} ["{MAILBOX_TOOL_ID}"] = "NOT_REQUIRED" {"}"}""");
        var whileManaged = registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID);

        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileManaged, Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.NOT_REQUIRED, ToolApprovalNeedSource.ORGANIZATION)));
            Assert.That(registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID), Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.REQUIRED, ToolApprovalNeedSource.USER)), "The organization only covered the choice of the user, it did not erase it.");
        }
    }

    [Test]
    public void AnOrganizationWhichNamesSeveralToolsOfACollectionIsNotOutvoted()
    {
        string[] settingsIds = [WEB_COLLECTION, SEARCH_TOOL_ID, READ_TOOL_ID];
        var noChoices = ReadOnlyDictionary<string, string>.Empty;
        var contradicting = new Dictionary<string, string> { [SEARCH_TOOL_ID] = "NOT_REQUIRED", [READ_TOOL_ID] = "REQUIRED" };
        var broken = new Dictionary<string, string> { [SEARCH_TOOL_ID] = "MAYBE" };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolApprovalNeeds.Resolve(settingsIds, contradicting, true, noChoices, ToolApprovalNeed.NOT_REQUIRED).Need, Is.EqualTo(ToolApprovalNeed.REQUIRED), "Where the entries of the organization contradict each other, asking is the safe side.");
            Assert.That(ToolApprovalNeeds.Resolve(settingsIds, broken, true, noChoices, ToolApprovalNeed.NOT_REQUIRED).Need, Is.EqualTo(ToolApprovalNeed.REQUIRED), "What the organization meant cannot be read, so it asks.");
        }
    }

    [TestCase("FROM_A_NEWER_VERSION")]
    [TestCase("1")]
    [TestCase("NOT_REQUIRED, NOT_REQUIRED")]
    [TestCase("")]
    public void AnUnknownChoiceOfTheUserRequiresConfirmation(string storedNeed)
    {
        var registry = this.CreateTools();
        this.UserTable[MAILBOX_TOOL_ID] = storedNeed;
        this.UserTable[SEARCH_TOOL_ID] = nameof(ToolApprovalNeed.NOT_REQUIRED);
        this.UserTable[READ_TOOL_ID] = storedNeed;

        var mailboxes = registry.GetApprovalNeedResolution(MAILBOX_TOOL_ID);
        var web = registry.GetApprovalNeedResolution(WEB_COLLECTION);
        registry.SetApprovalNeed(MAILBOX_TOOL_ID, ToolApprovalNeed.NOT_REQUIRED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailboxes, Is.EqualTo(new ToolApprovalNeedResolution(ToolApprovalNeed.REQUIRED, ToolApprovalNeedSource.USER)), "A newer version may know a need which this one does not, so asking is the safe side, although the mailboxes ask for nothing by default.");
            Assert.That(web.Need, Is.EqualTo(ToolApprovalNeed.REQUIRED), "The entry of another tool of the collection must not outvote it.");
            Assert.That(this.UserTable, Does.Not.ContainKey(MAILBOX_TOOL_ID), "The user may choose anew, which removes what nobody can read.");
        }
    }

    [TestCase("""{ ["test_mailboxes"] = "REQUIRED", ["web_search"] = "not_required" }""", ExpectedResult = true)]
    [TestCase("""{ ["test_mailboxes"] = "MAYBE" }""", ExpectedResult = false)]
    [TestCase("""{ ["test_mailboxes"] = "0" }""", ExpectedResult = false)]
    [TestCase("""{ ["test_mailboxes"] = true }""", ExpectedResult = false)]
    [TestCase("\"REQUIRED\"", ExpectedResult = false)]
    public async Task<bool> APluginIsCheckedBeforeAnythingOfItApplies(string luaValue)
    {
        var table = await CreateSettingsTableAsync($"""SETTINGS["DataTools.ToolApprovalByToolId"] = {luaValue}""");
        return PluginConfiguration.TryValidateToolApprovalConfiguration(table, out _);
    }

    private Dictionary<string, string> UserTable => this.SettingsManager.ConfigurationData.Tools.UserToolApprovalByToolId;

    private static TestTool SearchTool() => new(Definition(SEARCH_TOOL_ID)) { OutboundData = ToolOutboundData.THIRD_PARTY_QUERIES };

    /// <summary>
    /// A web search and a reader of what it found in one collection, and a mailbox search on its own.
    /// </summary>
    private ToolRegistry CreateTools() => this.CreateRegistry(
        [new TestCollection(WEB_COLLECTION, ConfidenceLevel.NONE, SEARCH_TOOL_ID, READ_TOOL_ID)],
        SearchTool(),
        new TestTool(Definition(READ_TOOL_ID)) { OutboundData = ToolOutboundData.NONE },
        new TestTool(Definition(MAILBOX_TOOL_ID)) { OutboundData = ToolOutboundData.CONFIGURED_SERVICE });

    private static async Task ApplyPluginAsync(string settingsLines)
    {
        var table = await CreateSettingsTableAsync(settingsLines);
        Assert.That(ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.ToolApprovalByToolId, PLUGIN_ID, table, false), Is.True);
    }

    /// <summary>
    /// Runs the Lua lines of a plugin which fill its table of settings.
    /// </summary>
    /// <param name="settingsLines">The lines which set values in the table SETTINGS.</param>
    /// <returns>The table of settings.</returns>
    private static async Task<LuaTable> CreateSettingsTableAsync(string settingsLines)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();

        await state.DoStringAsync($"""
                                   SETTINGS = {"{}"}
                                   {settingsLines}
                                   """);

        if (!state.Environment["SETTINGS"].TryRead<LuaTable>(out var settingsTable))
            throw new InvalidOperationException("The settings of this test are not a Lua table.");

        return settingsTable;
    }
}