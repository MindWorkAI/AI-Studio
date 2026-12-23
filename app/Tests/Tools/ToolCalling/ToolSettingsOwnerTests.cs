using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that tools which name the same settings owner share their settings, and that every other tool keeps its own where it was.
/// </summary>
/// <remarks>
/// The tools of one connection of a plugin reach the same service, so the user enters its address
/// and its password once, and an organization fixes them once. What these tests guard is that every
/// way to the settings asks for the owner: a way which still used the ID of the tool would show one
/// tool as configured and the other as not, or lose a password the user entered.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSettingsOwnerTests : ToolRegistryTestBase
{
    private const string OWNER_ID = "acme_hr";

    // Field names of a connection hold a dot, as "connection.field":
    private const string ADDRESS = "hr_db.url";
    private const string USER = "hr_db.user";
    private const string PASSWORD = "hr_db.password";

    [Test]
    public void AToolWithoutOwnerIsItsOwnOwner()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolSettingsService.GetSettingsOwnerId(Definition()), Is.EqualTo(TOOL_ID));
            Assert.That(ToolSettingsService.GetSettingsOwnerId(SearchDefinition()), Is.EqualTo(OWNER_ID));
        }
    }

    [Test]
    public async Task ToolsOfOneOwnerShareTheirSettings()
    {
        var service = this.CreateToolSettingsService();
        await service.SaveSettingsAsync(SearchDefinition(), new Dictionary<string, string> { [ADDRESS] = "https://hr.example.org" });

        var valuesOfTheOtherTool = await service.GetSettingsAsync(ListDefinition());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(valuesOfTheOtherTool[ADDRESS], Is.EqualTo("https://hr.example.org"), "The other tool reads what was saved for the first one.");
            Assert.That(this.SettingsManager.ConfigurationData.Tools.Settings.Keys, Is.EqualTo(new[] { OWNER_ID }), "Nothing is stored under the IDs of the tools.");
        }
    }

    [Test]
    public async Task SavingTheToolsOfOneOwnerTogetherWritesEveryField()
    {
        var service = this.CreateToolSettingsService();
        await service.SaveSettingsAsync([SearchDefinition(), ListDefinition()], new Dictionary<string, string> { [ADDRESS] = "https://hr.example.org", [USER] = "svc-reader" });

        Assert.That(this.SettingsManager.ConfigurationData.Tools.Settings[OWNER_ID], Is.EquivalentTo(new Dictionary<string, string> { [ADDRESS] = "https://hr.example.org", [USER] = "svc-reader" }), "The field only the second tool declares is saved as well.");
    }

    [Test]
    public async Task ToolsOfTwoOwnersCannotBeReadOrSavedTogether()
    {
        var service = this.CreateToolSettingsService();
        using (Assert.EnterMultipleScope())
        {
            await Assert.ThrowsAsync<ArgumentException>(() => service.GetSettingsAsync([SearchDefinition(), Definition(requiresSetting: true)]));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveSettingsAsync([SearchDefinition(), Definition(requiresSetting: true)], new Dictionary<string, string>()));
        }
    }

    [Test]
    public async Task ReadingTheToolsOfOneOwnerTogetherAsksTheKeyringOnce()
    {
        using var runtime = new FakeRuntime("unused");
        using var rustService = new RustService(runtime);
        rustService.SetLogger(NullLogger<RustService>.Instance);
        var service = new ToolSettingsService(this.SettingsManager, rustService, NullLogger<ToolSettingsService>.Instance);
        this.SettingsManager.ConfigurationData.Tools.Settings[OWNER_ID] = new() { [ADDRESS] = "https://hr.example.org", [USER] = "svc-reader" };

        var values = await service.GetSettingsAsync([SearchDefinition(), ReadDefinition(), ExportDefinition()]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(runtime.RequestedSecrets, Is.EqualTo(new[] { $"tool::{OWNER_ID}::{PASSWORD}" }), "A password manager asks once for the password both tools declare, not once per tool.");
            Assert.That(values, Is.EquivalentTo(new Dictionary<string, string> { [ADDRESS] = "https://hr.example.org", [USER] = "svc-reader" }), "A field only a later tool declares is read as well.");
        }
    }

    [Test]
    public async Task ListingAndOfferingToolsAsksTheKeyringOncePerOwner()
    {
        using var runtime = new FakeRuntime("unused");
        using var rustService = new RustService(runtime);
        rustService.SetLogger(NullLogger<RustService>.Instance);
        var service = new ToolSettingsService(this.SettingsManager, rustService, NullLogger<ToolSettingsService>.Instance);
        this.SettingsManager.ConfigurationData.Tools.Settings[OWNER_ID] = new() { [ADDRESS] = "https://hr.example.org" };
        ToolDefinition[] definitions = [SearchDefinition(), ReadDefinition(), ExportDefinition()];
        var registry = new ToolRegistry([new CodeToolSource(definitions.Select(definition => new TestTool(definition)), [])], this.SettingsManager, service, NullLogger<ToolRegistry>.Instance);

        var catalog = await registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT);
        var secretsForTheCatalog = runtime.RequestedSecrets;
        var runnableTools = await registry.GetRunnableToolsAsync(this.ContextFor(ToolCapableProvider()), definitions.Select(definition => definition.Id), mayRunTools: true);
        var secretsForTheRequest = runtime.RequestedSecrets.Skip(secretsForTheCatalog.Count);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(secretsForTheCatalog, Is.EqualTo(new[] { $"tool::{OWNER_ID}::{PASSWORD}" }));
            Assert.That(secretsForTheRequest, Is.EqualTo(new[] { $"tool::{OWNER_ID}::{PASSWORD}" }), "Each request asks again, since the user may have entered the password meanwhile.");
            Assert.That(catalog.Where(item => item.ConfigurationState.IsConfigured).Select(item => item.Id), Is.EqualTo(new[] { SearchDefinition().Id }), "Only the search works without the password.");
            Assert.That(runnableTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { SearchDefinition().Id }));
        }
    }

    [Test]
    public async Task AnOrganizationAddressesASettingByTheOwner()
    {
        var tools = this.SettingsManager.ConfigurationData.Tools;
        tools.LockedToolSettings[$"{OWNER_ID}.{ADDRESS}"] = "https://hr.example.org";
        tools.DefaultToolSettings[$"{OWNER_ID}.{USER}"] = "svc-reader";

        //
        // A secret an organization locked arrives encrypted with its enterprise secret. This test
        // has none, so the value stays out, but the field is locked all the same. A secret has no
        // pre-filled default on purpose, see ToolSettingsService.GetSettingsAsync:
        //
        tools.LockedToolSettings[$"{OWNER_ID}.{PASSWORD}"] = "ENC:test-key_AbC-123.xyz";

        var service = this.CreateToolSettingsService();
        var values = await service.GetSettingsAsync(ReadDefinition());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(values[ADDRESS], Is.EqualTo("https://hr.example.org"));
            Assert.That(values[USER], Is.EqualTo("svc-reader"));
            Assert.That(values.ContainsKey(PASSWORD), Is.False);
            Assert.That(service.IsFieldLocked(SearchDefinition(), ADDRESS), Is.True, "The lock holds for every tool of the owner.");
            Assert.That(service.IsFieldLocked(ReadDefinition(), PASSWORD), Is.True);
            Assert.That(service.IsFieldLocked(ListDefinition(), USER), Is.False, "A pre-filled default stays the user's to change.");
        }
    }

    [Test]
    public async Task TheKeyringKnowsASecretByTheOwner()
    {
        using var runtime = new FakeRuntime("unused");
        using var rustService = new RustService(runtime);
        rustService.SetLogger(NullLogger<RustService>.Instance);
        var service = new ToolSettingsService(this.SettingsManager, rustService, NullLogger<ToolSettingsService>.Instance);

        await service.GetSettingsAsync(ReadDefinition());
        await service.GetSettingsAsync(Definition() with { SettingsSchema = ToolSettingsSchemaBuilder.Create().OptionalAPIKey("tavily.apiKey").Build() });

        Assert.That(runtime.RequestedSecrets, Is.EqualTo(new[] { $"tool::{OWNER_ID}::{PASSWORD}", $"tool::{TOOL_ID}::tavily.apiKey" }), "A tool without an owner finds its secret where it always was.");
    }

    [Test]
    public async Task AToolWithoutOwnerKeepsItsSettingsWhereTheyWere()
    {
        var tools = this.SettingsManager.ConfigurationData.Tools;
        tools.Settings[TOOL_ID] = new() { [REQUIRED_SETTING] = "https://search.example.org" };
        tools.LockedToolSettings[$"{TOOL_ID}.{ADDRESS}"] = "https://locked.example.org";
        var definition = Definition() with { SettingsSchema = ToolSettingsSchemaBuilder.Create().Required(REQUIRED_SETTING).Optional(ADDRESS).Build() };

        var service = this.CreateToolSettingsService();
        var values = await service.GetSettingsAsync(definition);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(values[REQUIRED_SETTING], Is.EqualTo("https://search.example.org"));
            Assert.That(values[ADDRESS], Is.EqualTo("https://locked.example.org"));
            Assert.That(service.IsFieldLocked(definition, ADDRESS), Is.True);
        }
    }

    /// <summary>
    /// A tool of the connection which searches: it knows the address.
    /// </summary>
    private static ToolDefinition SearchDefinition() => Definition("acme_hr_search") with
    {
        SettingsOwnerId = OWNER_ID,
        SettingsSchema = ToolSettingsSchemaBuilder.Create().Required(ADDRESS).Build(),
    };

    /// <summary>
    /// A tool of the connection which lists entries: it knows the user name as well.
    /// </summary>
    private static ToolDefinition ListDefinition() => Definition("acme_hr_list") with
    {
        SettingsOwnerId = OWNER_ID,
        SettingsSchema = ToolSettingsSchemaBuilder.Create().Required(ADDRESS).Optional(USER).Build(),
    };

    /// <summary>
    /// A tool of the connection which reads an entry: it knows the password as well.
    /// </summary>
    private static ToolDefinition ReadDefinition() => Definition("acme_hr_read") with
    {
        SettingsOwnerId = OWNER_ID,
        SettingsSchema = ToolSettingsSchemaBuilder.Create().Required(ADDRESS).Optional(USER).RequiredSecret(PASSWORD).Build(),
    };

    /// <summary>
    /// A tool of the connection which exports entries: it knows only the password.
    /// </summary>
    private static ToolDefinition ExportDefinition() => Definition("acme_hr_export") with
    {
        SettingsOwnerId = OWNER_ID,
        SettingsSchema = ToolSettingsSchemaBuilder.Create().RequiredSecret(PASSWORD).Build(),
    };
}