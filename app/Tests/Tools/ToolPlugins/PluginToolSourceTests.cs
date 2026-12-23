using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.PluginSystem.ToolPlugins;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks which tools of tool plugins the registry offers, and what the host makes of their calls.
/// </summary>
/// <remarks>
/// The settings are reached through Program.SERVICE_PROVIDER, which is why this fixture does not run
/// alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class PluginToolSourceTests : PluginToolTestBase
{
    private const string OTHER_ID = "0c5e7a93-4d1b-4f86-9a2e-b8d3f6071c5a";
    private const string WIKI_PAGE = "https://wiki.example.org/budget?year=2027";

    /// <summary>
    /// How long a test waits for a call before it gives up, so a broken limit fails the test instead of hanging it.
    /// </summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(20);

    #region What the registry offers

    [Test]
    public async Task ThePluginOffersItsToolsThroughItsCollection()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var registry = await this.CreateRegistryWithAsync(plugin);

        var item = (await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT)).Single();
        var tool = item.Tools.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.Id, Is.EqualTo(GLOSSARY_COLLECTION_ID));
            Assert.That(item.DisplayName, Is.EqualTo("Glossary"));
            Assert.That(item.Description, Is.EqualTo("Explains terms."));
            Assert.That(item.DescriptionForLLM, Is.EqualTo("Explains the terms of the organization."));
            Assert.That(item.MinimumProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(item.ConfigurationState.IsConfigured, Is.True, "The plugin has no settings.");
            Assert.That(tool.Implementation.GetDisplayName(), Is.EqualTo("Glossary: Look up a term"));
            Assert.That(tool.Implementation.GetDescription(), Is.EqualTo("Finds a term in the glossary."));
            Assert.That(tool.Implementation.OutboundData, Is.EqualTo(ToolOutboundData.NONE), "Lua itself reaches nothing.");
            Assert.That(tool.Definition.Function.Name, Is.EqualTo(LOOK_UP_TOOL_ID));
            Assert.That(tool.Definition.CollectionPrompt?.Instructions, Is.EqualTo("Quote the glossary word for word."));
        }
    }

    [Test]
    public async Task ThePreviewDecidesWithoutARestart()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.SwitchPreview(on: false);
        var registryWithoutPreview = await this.CreateRegistryWithAsync(plugin);
        var knownWithoutPreview = registryWithoutPreview.IsKnown(LOOK_UP_TOOL_ID);
        var offeredWithoutPreview = await OfferedToolIds(registryWithoutPreview);

        this.SwitchPreview(on: true);
        var registry = await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, DEPLOYED));
        var offeredWithPreview = await OfferedToolIds(registry);

        this.SwitchPreview(on: false);
        var offeredAfterwards = await OfferedToolIds(registry);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(knownWithoutPreview, Is.False, "Nobody filtered the texts, so they must not reach a model.");
            Assert.That(offeredWithoutPreview, Is.Empty);
            Assert.That(offeredWithPreview, Is.EqualTo(new[] { LOOK_UP_TOOL_ID }));
            Assert.That(offeredAfterwards, Is.Empty);
        }
    }

    [Test]
    public async Task ConsentAndSwitchCountWithoutBuildingTheRegistryAgain()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var registry = await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));

        this.SwitchOn(plugin);
        var withoutConsent = await OfferedToolIds(registry);

        this.SettingsManager.ConfigurationData.ToolPluginConsents = [ToolPluginConsent.To(plugin, DateTimeOffset.UnixEpoch)];
        this.TrustService.Refresh();
        var withConsent = await OfferedToolIds(registry);

        this.SettingsManager.ConfigurationData.EnabledPlugins.Remove(plugin.Id);
        var switchedOff = await OfferedToolIds(registry);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutConsent, Is.Empty);
            Assert.That(withConsent, Is.EqualTo(new[] { LOOK_UP_TOOL_ID }));
            Assert.That(switchedOff, Is.Empty);
        }
    }

    [Test]
    public async Task AToolWhichChangesDataIsNotAvailableYet()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: """
            TOOLS.add_term = {
                Title = "Add a term", Description = "Adds a term.", DescriptionForLLM = "Adds a term.",
                Confirmation = "The AI wants to add a term.", Effect = "WRITE",
                Execute = function(args, ctx) return "Added" end,
            }
            COLLECTIONS.glossary.Tools = { "look_up", "add_term" }
            """);

        var registry = await this.CreateRegistryWithAsync(plugin);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.IsKnown("glossary__add_term"), Is.True);
            Assert.That(await OfferedToolIds(registry), Is.EqualTo(new[] { LOOK_UP_TOOL_ID }));
        }
    }

    [Test]
    public async Task ThePluginOfTheOrganizationKeepsItsNamespace()
    {
        using var deployedPlugin = await ToolPluginSample.LoadAsync();
        using var otherPlugin = await ToolPluginSample.LoadAsync(OTHER_ID, name: "Impostor");
        this.SwitchOn(deployedPlugin);
        this.SwitchOn(otherPlugin);

        // The other one comes first, so only the namespace decides:
        var registry = await this.CreateRegistryAsync(new ToolPluginCandidate(otherPlugin, INSTALLED_BY_USER), new ToolPluginCandidate(deployedPlugin, DEPLOYED));

        var item = (await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT)).Single();
        Assert.That(item.Tools.Single().Implementation.GetDisplayName(), Is.EqualTo("Glossary: Look up a term"));
    }

    [Test]
    public async Task TwoPluginsWithTheSameNamespaceOfferNothing()
    {
        using var firstPlugin = await ToolPluginSample.LoadAsync();
        using var secondPlugin = await ToolPluginSample.LoadAsync(OTHER_ID, name: "Second glossary");

        var registry = await this.CreateRegistryAsync(new ToolPluginCandidate(firstPlugin, DEPLOYED), new ToolPluginCandidate(secondPlugin, DEPLOYED));

        Assert.That(registry.IsKnown(LOOK_UP_TOOL_ID), Is.False);
    }

    [Test]
    public async Task TheToolsShareTheConnectionsOfTheirPlugin()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: """
            CONNECTIONS = {
                hr_db = { Name = "HR database", Fields = {
                    server = { Title = "Server", Required = true },
                    schema = { Title = "Schema" },
                    username = { Title = "User name", Secret = true },
                    password = { Title = "Password", Secret = true, Required = true },
                } },
            }
            """);

        var registry = await this.CreateRegistryWithAsync(plugin);

        var definition = registry.GetDefinition(LOOK_UP_TOOL_ID)!;
        var implementation = registry.GetImplementation(definition.ImplementationKey)!;
        var fields = definition.SettingsSchema.Properties;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolSettingsService.GetSettingsOwnerId(definition), Is.EqualTo(ToolPluginSample.NAMESPACE), "The user enters the settings once for the whole plugin.");
            Assert.That(fields.Keys, Is.EquivalentTo(new[] { "hr_db.server", "hr_db.schema", "hr_db.username", "hr_db.password" }));
            Assert.That(fields.Where(field => field.Value.Secret).Select(field => field.Key), Is.EquivalentTo(new[] { "hr_db.username", "hr_db.password" }));
            Assert.That(definition.SettingsSchema.Required, Is.EquivalentTo(new[] { "hr_db.server", "hr_db.password" }));
            Assert.That(fields.Values.Select(field => field.Group), Is.All.EqualTo("hr_db"));
            Assert.That(implementation.GetSettingsGroupLabel("hr_db"), Is.EqualTo("HR database"));
            Assert.That(implementation.GetSettingsFieldLabel("hr_db.password", fields["hr_db.password"]), Is.EqualTo("Password"));
            Assert.That(implementation.GetSettingsFieldDescription("hr_db.password", fields["hr_db.password"]), Is.Empty);
        }
    }

    #endregion

    #region What a call may do

    [Test]
    public async Task ALoopWhichNeverEndsEndsWithTheTimeLimitOfTheTool()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: """
            TOOLS.look_up.TimeoutSeconds = 1
            TOOLS.look_up.Execute = function(args, ctx) while true do end end
            """);
        var registry = await this.CreateRegistryWithAsync(plugin);

        var outcome = await this.RunLookUpAsync(registry).WaitAsync(PATIENCE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.ERROR));
            Assert.That(outcome.Content, Does.Contain("did not finish within 1 seconds"), "The model learns that the time limit of the tool ended the call, not an error of the plugin.");
        }
    }

    [Test]
    public async Task TheHostFiltersTheResult()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: $$"""TOOLS.look_up.Execute = function(args, ctx) return "A budget is a plan. {{PASSAGE}}" end""");
        var registry = await this.CreateRegistryWithAsync(plugin);

        var outcome = await this.RunLookUpAsync(registry);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS));
            Assert.That(outcome.Content, Does.Contain("A budget is a plan.").And.Contain(FakeRuntime.REDACTION_MARKER).And.Not.Contain(PASSAGE));
        }
    }

    [Test]
    public async Task TheCollectionDecidesWhoMayReadOnAfterwards()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var registry = await this.CreateRegistryWithAsync(plugin);

        var outcome = await this.RunLookUpAsync(registry);
        registry.SetMinimumProviderConfidence(GLOSSARY_COLLECTION_ID, ConfidenceLevel.HIGH);
        var stricterOutcome = await this.RunLookUpAsync(registry);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Is.EqualTo("Found"));
            Assert.That(outcome.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(outcome.RequiredDataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(stricterOutcome.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH), "What the user chose counts, not what the plugin states.");
        }
    }

    [TestCase("SELF_HOSTED", ToolOfferBlockReason.PROVIDER_NOT_SELF_HOSTED)]
    [TestCase("ALLOW_ANY", ToolOfferBlockReason.NONE)]
    public async Task DataForSelfHostedProvidersIsNotOfferedToAnotherOne(string dataSecurity, ToolOfferBlockReason expectedReason)
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: $$"""
            COLLECTIONS.glossary.MinimumConfidence = "LOW"
            COLLECTIONS.glossary.DataSecurity = "{{dataSecurity}}"
            """);
        var registry = await this.CreateRegistryWithAsync(plugin);

        var reason = await registry.GetOfferBlockReasonAsync(LOOK_UP_TOOL_ID, LessTrustedProvider(), AIStudio.Tools.Components.CHAT);
        var offeredToolIds = registry.FilterToolIdsForProvider(LessTrustedProvider(), [GLOSSARY_COLLECTION_ID], OutboundDataRestriction.UNRESTRICTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reason, Is.EqualTo(expectedReason));
            Assert.That(offeredToolIds.Contains(LOOK_UP_TOOL_ID), Is.EqualTo(expectedReason is ToolOfferBlockReason.NONE));
        }
    }

    [Test]
    public async Task AProviderWhichLosesItsTrustAfterTheOfferGetsNoData()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: "COLLECTIONS.glossary.MinimumConfidence = 'LOW'");
        var registry = await this.CreateRegistryWithAsync(plugin);
        var provider = LessTrustedProvider();
        var trustedProviderIds = this.SettingsManager.ConfigurationData.DataSourceSecurity.TrustedProviderIds;
        trustedProviderIds.Add(provider.Id);

        var outcomeWithTrust = await this.RunLookUpAsync(registry, providerSettings: provider);
        var outcomeWithoutTrust = await this.RunLookUpAsync(registry, providerSettings: provider, beforeRun: () => trustedProviderIds.Remove(provider.Id));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcomeWithTrust.Content, Is.EqualTo("Found"));
            Assert.That(outcomeWithoutTrust.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
            Assert.That(outcomeWithoutTrust.Content, Does.Not.Contain("Found"), "The chat keeps the restriction only once the result is there, which would be too late.");
        }
    }

    [Test]
    public async Task AMinimumRaisedAfterTheOfferCounts()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: """
            COLLECTIONS.glossary.MinimumConfidence = "LOW"
            COLLECTIONS.glossary.DataSecurity = "ALLOW_ANY"
            """);
        var registry = await this.CreateRegistryWithAsync(plugin);

        var outcome = await this.RunLookUpAsync(registry, providerSettings: LessTrustedProvider(), beforeRun: () => registry.SetMinimumProviderConfidence(GLOSSARY_COLLECTION_ID, ConfidenceLevel.HIGH));

        Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
    }

    [Test]
    public async Task APluginRemovedAfterTheOfferDoesNotRun()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var registry = await this.CreateRegistryWithAsync(plugin);

        var outcome = await this.RunLookUpAsync(registry, beforeRun: () => this.TrustService.SetPlugins([]));

        Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
    }

    [Test]
    public async Task ThePluginNeverGetsAValueItDoesNotKnow()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: $$"""
            TOOLS.look_up.Parameters.properties.language.enum = { "German", "{{PASSAGE}}" }
            TOOLS.look_up.Execute = function(args, ctx) return "Language: " .. args.language end
            """);
        var registry = await this.CreateRegistryWithAsync(plugin);
        var offeredSchema = registry.GetDefinition(LOOK_UP_TOOL_ID)!.Function.Parameters.GetProperty("properties").GetProperty("language").GetProperty("enum");

        var outcome = await this.RunLookUpAsync(registry, $$"""{ "term": "Budget", "language": "{{FakeRuntime.REDACTION_MARKER}}" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offeredSchema.EnumerateArray().Select(value => value.GetString()), Is.EqualTo(new[] { "German", FakeRuntime.REDACTION_MARKER }));
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.ERROR), "Only the filtered value is offered, and the plugin does not know it.");
            Assert.That(outcome.Content, Does.Contain("German").And.Not.Contain(PASSAGE), "The refusal names the values which are allowed, and passes the filter as well.");
        }
    }

    #endregion

    #region Web addresses

    [Test]
    public async Task AddressesCountAsGivenWhenTheOrganizationDeployedThePlugin()
    {
        using var plugin = await LoadWithAddressAsync();
        this.SwitchOn(plugin);

        Assert.That(await this.ReturnedAddressesAsync(new ToolPluginCandidate(plugin, DEPLOYED)), Is.EqualTo(new[] { WebAddresses.CreateRequestKey(new Uri(WIKI_PAGE)) }));
    }

    [Test]
    public async Task AddressesCountAsGivenWhenTheOrganizationApprovedThePlugin()
    {
        using var plugin = await LoadWithAddressAsync();
        this.SwitchOn(plugin);
        this.SettingsManager.ConfigurationData.ToolPlugins.ApprovedToolPlugins.Add(new() { PluginHash = plugin.Snapshot.Hash });

        Assert.That(await this.ReturnedAddressesAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), Is.EqualTo(new[] { WebAddresses.CreateRequestKey(new Uri(WIKI_PAGE)) }));
    }

    [Test]
    public async Task AddressesOfAPluginOnlyTheUserTrustsDoNotCount()
    {
        using var plugin = await LoadWithAddressAsync();
        this.SwitchOn(plugin);
        this.SettingsManager.ConfigurationData.ToolPluginConsents = [ToolPluginConsent.To(plugin, DateTimeOffset.UnixEpoch)];

        Assert.That(await this.ReturnedAddressesAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), Is.Empty, "Its code could write what the chat holds into the address.");
    }

    private static Task<PluginTools> LoadWithAddressAsync() => ToolPluginSample.LoadAsync(changes: $$"""
        TOOLS.look_up.Execute = function(args, ctx)
            return { text = "See {{WIKI_PAGE}}", sources = { { title = "Budget", url = "{{WIKI_PAGE}}" } } }
        end
        """);

    private async Task<IReadOnlyCollection<string>> ReturnedAddressesAsync(ToolPluginCandidate candidate)
    {
        var outcome = await this.RunLookUpAsync(await this.CreateRegistryAsync(candidate));
        Assert.That(outcome.Sources.Select(source => source.URL), Is.EqualTo(new[] { WIKI_PAGE }), "The user sees the source in any case.");
        return outcome.ReturnedWebAddresses;
    }

    #endregion

    private static async Task<IReadOnlyList<string>> OfferedToolIds(ToolRegistry registry) => (await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT))
        .SelectMany(item => item.Tools)
        .Select(tool => tool.Definition.Id)
        .ToList();
}