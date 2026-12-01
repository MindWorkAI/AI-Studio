using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

using Lua;
using Lua.Standard;

using ToolComponents = AIStudio.Tools.Components;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that the tool selection of an assistant follows a configuration plugin, locked or as an editable default.
/// </summary>
/// <remarks>
/// The sources count in this order: a locked preset of the organization, the user's own choice, an
/// editable preset of the organization, and the factory default. A preset for one assistant must
/// leave the others alone. The managed state of each setting is static, which is why this fixture
/// does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSelectionPresetsTests : ToolRegistryTestBase
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("5c1e8f3a-9b72-4d06-a4e8-3f2b7d9c0e51");

    private const string OTHER_TOOL_ID = "other_tool";
    private const ToolComponents ASSISTANT = ToolComponents.LEGAL_CHECK_ASSISTANT;
    private const ToolComponents OTHER_ASSISTANT = ToolComponents.AGENDA_ASSISTANT;

    [TearDown]
    public void ReleaseManagedSettings() => ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

    [Test]
    public async Task ALockedVisibilityWinsOverTheUsersChoice()
    {
        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, true);
        await ProcessAsync("DataLegalCheck.ShowToolSelection", "false", allowUserOverride: false);

        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False);
            Assert.That(ToolSelectionPresets.GetVisibility(ASSISTANT).IsLocked, Is.True, "The settings show the switch locked.");
            Assert.That(this.SettingsManager.IsToolSelectionVisible(OTHER_ASSISTANT), Is.True, "Another assistant keeps its factory default.");
        }
    }

    [Test]
    public async Task AnEditableVisibilityGivesWayToTheUsersChoice()
    {
        await ProcessAsync("DataLegalCheck.ShowToolSelection", "false", allowUserOverride: true);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False, "Without an own choice, the organization's default counts, not the factory one.");

        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, true);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.True);
    }

    [Test]
    public async Task LockedToolsWinOverTheUsersChoice()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        this.SettingsManager.ConfigurationData.Tools.DefaultToolIdsByComponent[ASSISTANT.ToString()] = [OTHER_TOOL_ID];
        await ProcessAsync("DataLegalCheck.PreselectedToolIds", $"{{ \"{TOOL_ID}\" }}", allowUserOverride: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { TOOL_ID }));
            Assert.That(ToolSelectionPresets.GetToolIds(ASSISTANT).IsLocked, Is.True, "The settings show the tools locked.");
            Assert.That(registry.GetDefaultToolIds(OTHER_ASSISTANT), Is.Empty, "Another assistant keeps its factory default.");
        }
    }

    [Test]
    public async Task EditableToolsGiveWayToTheUsersChoice()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        await ProcessAsync("DataLegalCheck.PreselectedToolIds", $"{{ \"{TOOL_ID}\" }}", allowUserOverride: true);
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { TOOL_ID }), "Without an own choice, the organization's default counts.");

        this.SettingsManager.ConfigurationData.Tools.DefaultToolIdsByComponent[ASSISTANT.ToString()] = [];
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.Empty, "The user chose to preselect nothing.");
    }

    [Test]
    public async Task RemovingThePluginHandsTheChoiceBack()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        this.SettingsManager.ConfigurationData.Tools.DefaultToolIdsByComponent[ASSISTANT.ToString()] = [OTHER_TOOL_ID];
        await ProcessAsync("DataLegalCheck.PreselectedToolIds", $"{{ \"{TOOL_ID}\" }}", allowUserOverride: false);

        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { OTHER_TOOL_ID }), "The user's own choice was never touched.");
    }

    /// <summary>
    /// Checks that every tool setting of an assistant reaches its component, and that every component
    /// with a tool selection by default has such settings.
    /// </summary>
    /// <remarks>
    /// ManagedSettingsCoverageTests makes sure that a configuration plugin can set ShowToolSelection
    /// and PreselectedToolIds of each data class, but not that ToolSelectionPresets maps them to a
    /// component. Without that mapping, the plugin's value is stored and locked, plugin.lua documents
    /// its key, and still nothing shows or preselects the tools. The test locks each of these settings
    /// on its own and looks for the components which report it.
    /// </remarks>
    [Test]
    public void EveryToolSettingOfAnAssistantReachesExactlyOneComponent()
    {
        const string VISIBILITY_SUFFIX = $".{nameof(DataLegalCheck.ShowToolSelection)}";
        const string TOOL_IDS_SUFFIX = $".{nameof(DataLegalCheck.PreselectedToolIds)}";

        var toolSettings = ManagedConfiguration.RegisteredSettings
            .Where(setting => setting.SettingName.EndsWith(VISIBILITY_SUFFIX, StringComparison.Ordinal) || setting.SettingName.EndsWith(TOOL_IDS_SUFFIX, StringComparison.Ordinal))
            .OrderBy(setting => setting.SettingName, StringComparer.Ordinal)
            .ToList();

        var components = Enum.GetValues<ToolComponents>();
        var componentsWithVisibility = new HashSet<ToolComponents>();
        var componentsWithToolIds = new HashSet<ToolComponents>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(toolSettings.Select(setting => setting.SettingName), Does.Contain("DataLegalCheck.ShowToolSelection").And.Contain("DataLegalCheck.PreselectedToolIds"), "No tool setting of an assistant is registered, so this test would check nothing.");

            foreach (var setting in toolSettings)
            {
                var isVisibility = setting.SettingName.EndsWith(VISIBILITY_SUFFIX, StringComparison.Ordinal);
                setting.LockConfiguration(PLUGIN_ID);

                var reachedComponents = components
                    .Where(component => isVisibility ? ToolSelectionPresets.GetVisibility(component).IsLocked : ToolSelectionPresets.GetToolIds(component).IsLocked)
                    .ToList();

                setting.ResetLockedConfiguration();
                (isVisibility ? componentsWithVisibility : componentsWithToolIds).UnionWith(reachedComponents);

                Assert.That(reachedComponents, Has.Count.EqualTo(1), $"The setting '{setting.SettingName}' reaches the components [{string.Join(", ", reachedComponents)}]. Map it to its component in ToolSelectionPresets, once.");
            }

            foreach (var component in components)
            {
                var factoryDefault = ToolSelectionFactoryDefaults.Get(component);
                if (factoryDefault is { IsVisible: true, IsAlwaysVisible: false })
                    Assert.That(componentsWithVisibility, Does.Contain(component), $"{component} shows its tool selection by default, but no configuration plugin can show or hide it. Give its data class the managed slot ShowToolSelection and map it in ToolSelectionPresets.GetVisibility.");

                if (factoryDefault.IsVisible)
                    Assert.That(componentsWithToolIds, Does.Contain(component), $"{component} shows its tool selection by default, but no configuration plugin can preselect its tools. Give its data class the managed slot PreselectedToolIds and map it in ToolSelectionPresets.GetToolIds.");
            }
        }
    }

    [Test]
    public async Task SwitchedOffToolsStayLockedDespiteAllowUserOverride()
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        await state.DoStringAsync($$"""
                                    SETTINGS = {}
                                    SETTINGS["DataTools.DisabledToolIds"] = { "{{TOOL_ID}}" }
                                    SETTINGS["DataTools.DisabledToolIds.AllowUserOverride"] = true
                                    """);

        if (!state.Environment["SETTINGS"].TryRead<LuaTable>(out var settingsTable))
            throw new InvalidOperationException("The settings of this test are not a Lua table.");

        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.DisabledToolIds, PLUGIN_ID, settingsTable, false);
        ManagedConfiguration.TryGet(x => x.Tools, x => x.DisabledToolIds, out var configMeta);

        Assert.That(configMeta.IsLocked, Is.True, "Only the preselected tools may be offered as an editable default; users must never undo what the organization switched off.");
    }

    /// <summary>
    /// Lets a configuration plugin set a tool setting of an assistant, as PluginConfiguration does.
    /// </summary>
    /// <param name="settingName">The name of the setting.</param>
    /// <param name="luaValue">The value as Lua code.</param>
    /// <param name="allowUserOverride">True when the plugin offers the value as an editable default instead of locking it.</param>
    private static async Task ProcessAsync(string settingName, string luaValue, bool allowUserOverride)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        await state.DoStringAsync($$"""
                                    SETTINGS = {}
                                    SETTINGS["{{settingName}}"] = {{luaValue}}
                                    SETTINGS["{{settingName}}.AllowUserOverride"] = {{(allowUserOverride ? "true" : "false")}}
                                    """);

        if (!state.Environment["SETTINGS"].TryRead<LuaTable>(out var settingsTable))
            throw new InvalidOperationException("The settings of this test are not a Lua table.");

        var processed = settingName.EndsWith(".ShowToolSelection", StringComparison.Ordinal)
            ? ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.ShowToolSelection, PLUGIN_ID, settingsTable, false)
            : ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectedToolIds, PLUGIN_ID, settingsTable, false, allowEditableDefault: true);

        if (!processed)
            throw new InvalidOperationException($"The plugin of this test could not set '{settingName}'.");
    }
}