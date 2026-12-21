using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;

using Lua;
using Lua.Standard;

using ToolComponents = AIStudio.Tools.Components;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the tool selection of each component: where it shows, which tools it preselects, and how a
/// configuration plugin presets or locks both.
/// </summary>
/// <remarks>
/// Both live in the settings of each component, so a configuration plugin manages them like any other setting:
/// a locked value replaces the user's own until the plugin is gone, and an editable default stays until the user
/// changes it. The managed state of each setting is static, which is why this fixture does not run alongside
/// others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSelectionSettingsTests : ToolRegistryTestBase
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("b9cd989f-5ddb-4f9a-8c5e-f45e22dbce69");

    private const string OTHER_TOOL_ID = "other_tool";
    private const ToolComponents ASSISTANT = ToolComponents.LEGAL_CHECK_ASSISTANT;
    private const ToolComponents OTHER_ASSISTANT = ToolComponents.AGENDA_ASSISTANT;

    private static readonly ToolComponents[] ALWAYS_VISIBLE =
    [
        ToolComponents.CHAT,
        ToolComponents.CODING_ASSISTANT,
        ToolComponents.SLIDE_BUILDER_ASSISTANT,
    ];

    private static readonly ToolComponents[] VISIBLE_BY_DEFAULT =
    [
        ToolComponents.META_ASSISTANT,
        ToolComponents.EMAIL_ASSISTANT,
        ToolComponents.SWOT_ANALYSIS_ASSISTANT,
        ToolComponents.MY_TASKS_ASSISTANT,
        ToolComponents.AGENDA_ASSISTANT,
        ToolComponents.JOB_POSTING_ASSISTANT,
        ToolComponents.LEGAL_CHECK_ASSISTANT,
        ToolComponents.ICON_FINDER_ASSISTANT,
    ];

    private static readonly ToolComponents[] HIDDEN_BY_DEFAULT =
    [
        ToolComponents.TRANSLATION_ASSISTANT,
        ToolComponents.TEXT_SUMMARIZER_ASSISTANT,
        ToolComponents.GRAMMAR_SPELLING_ASSISTANT,
        ToolComponents.REWRITE_ASSISTANT,
        ToolComponents.SYNONYMS_ASSISTANT,
        ToolComponents.BIAS_DAY_ASSISTANT,
        ToolComponents.I18N_ASSISTANT,
    ];

    [TearDown]
    public void ReleaseManagedSettings() => ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

    [Test]
    public void TheDefaultsShowTheSelectionWhereToolsMayHelp()
    {
        var data = new Data();
        using (Assert.EnterMultipleScope())
        {
            foreach (var component in Enum.GetValues<ToolComponents>())
            {
                var selection = component.GetToolSelection(data);
                var isVisible = ALWAYS_VISIBLE.Contains(component) || VISIBLE_BY_DEFAULT.Contains(component);

                Assert.That(selection.Placement, Is.EqualTo(ExpectedPlacement(component)), $"{component} shows its tool selection somewhere else.");
                Assert.That(selection.IsVisible, Is.EqualTo(isVisible), $"{component} {(isVisible ? "hides" : "shows")} its tool selection by default.");
                Assert.That(selection.Preselection?.PreselectedToolIds ?? [], Is.Empty, $"{component} preselects tools, but AI Studio preselects none by default.");
            }
        }
    }

    [Test]
    public void TheSettingsOfTheAssistantDecide()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        var settings = this.SettingsManager.ConfigurationData.LegalCheck;
        settings.ShowToolSelection = false;
        settings.PreselectedToolIds = [TOOL_ID];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False);
            Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { TOOL_ID }));
            Assert.That(this.SettingsManager.IsToolSelectionVisible(OTHER_ASSISTANT), Is.True, "Another assistant keeps its own settings.");
            Assert.That(registry.GetDefaultToolIds(OTHER_ASSISTANT), Is.Empty, "Another assistant keeps its own settings.");
        }
    }

    [Test]
    public async Task ALockedVisibilityReplacesTheUsersChoice()
    {
        this.SettingsManager.ConfigurationData.LegalCheck.ShowToolSelection = true;
        await ProcessAsync(nameof(DataLegalCheck.ShowToolSelection), "false", allowUserOverride: false);

        ManagedConfiguration.TryGet(x => x.LegalCheck, x => x.ShowToolSelection, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False);
            Assert.That(configMeta.IsLocked, Is.True, "The settings show the switch locked.");
            Assert.That(this.SettingsManager.IsToolSelectionVisible(OTHER_ASSISTANT), Is.True, "Another assistant keeps its own settings.");
        }
    }

    [Test]
    public async Task AnEditableVisibilityLetsTheUserChooseAgain()
    {
        await ProcessAsync(nameof(DataLegalCheck.ShowToolSelection), "false", allowUserOverride: true);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False, "The default of the organization applies.");

        this.SettingsManager.ConfigurationData.LegalCheck.ShowToolSelection = true;
        await ProcessAsync(nameof(DataLegalCheck.ShowToolSelection), "false", allowUserOverride: true);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.True, "Applying the plugin again keeps the choice the user made since.");
    }

    [Test]
    public async Task LockedToolsReplaceTheUsersChoice()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        this.SettingsManager.ConfigurationData.LegalCheck.PreselectedToolIds = [OTHER_TOOL_ID];
        await ProcessAsync(nameof(DataLegalCheck.PreselectedToolIds), $"{{ \"{TOOL_ID}\" }}", allowUserOverride: false);

        ManagedConfiguration.TryGet(x => x.LegalCheck, x => x.PreselectedToolIds, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { TOOL_ID }));
            Assert.That(configMeta.IsLocked, Is.True, "The settings show the tools locked.");
            Assert.That(registry.GetDefaultToolIds(OTHER_ASSISTANT), Is.Empty, "Another assistant keeps its own settings.");
        }
    }

    [Test]
    public async Task EditableToolsLetTheUserChooseAgain()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        await ProcessAsync(nameof(DataLegalCheck.PreselectedToolIds), $"{{ \"{TOOL_ID}\" }}", allowUserOverride: true);
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { TOOL_ID }), "The default of the organization applies.");

        this.SettingsManager.ConfigurationData.LegalCheck.PreselectedToolIds = [];
        await ProcessAsync(nameof(DataLegalCheck.PreselectedToolIds), $"{{ \"{TOOL_ID}\" }}", allowUserOverride: true);
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.Empty, "Applying the plugin again keeps the user's choice to preselect nothing.");
    }

    [Test]
    public async Task RemovingThePluginHandsTheChoiceBack()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        var settings = this.SettingsManager.ConfigurationData.LegalCheck;
        settings.ShowToolSelection = false;
        settings.PreselectedToolIds = [OTHER_TOOL_ID];
        await ProcessAsync(nameof(DataLegalCheck.ShowToolSelection), "true", allowUserOverride: false);
        await ProcessAsync(nameof(DataLegalCheck.PreselectedToolIds), $"{{ \"{TOOL_ID}\" }}", allowUserOverride: false);

        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False, "The user had hidden the selection.");
            Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { OTHER_TOOL_ID }), "The user had preselected another tool.");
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
    /// Checks that every registered ShowToolSelection and PreselectedToolIds belongs to exactly one component.
    /// </summary>
    /// <remarks>
    /// ManagedSettingsCoverageTests makes sure that a configuration plugin can set these settings, but not that
    /// ComponentsExtensions.GetToolSelection maps them to a component. Without that mapping, the plugin's value is
    /// stored and locked, plugin.lua documents its key, and still nothing shows or preselects the tools. A mapping
    /// to the settings of another assistant shows here as well, since those then belong to two components.
    /// </remarks>
    [Test]
    public void EveryToolSettingBelongsToExactlyOneComponent()
    {
        var data = new Data();
        var components = Enum.GetValues<ToolComponents>();
        var settingNames = ManagedConfiguration.RegisteredSettings
            .Select(setting => setting.SettingName)
            .Where(name => name.EndsWith($".{nameof(IOptionalToolSelection.ShowToolSelection)}", StringComparison.Ordinal) || name.EndsWith($".{nameof(IToolPreselection.PreselectedToolIds)}", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settingNames, Does.Contain("DataLegalCheck.ShowToolSelection").And.Contain("DataChat.PreselectedToolIds"), "No tool setting is registered, so this test would check nothing.");

            foreach (var settingName in settingNames)
            {
                var className = settingName[..settingName.IndexOf('.')];
                var owners = components
                    .Where(component => SettingsOf(component.GetToolSelection(data), settingName)?.GetType().Name == className)
                    .ToList();

                Assert.That(owners, Has.Count.EqualTo(1), $"The setting '{settingName}' belongs to the components [{string.Join(", ", owners)}]. Map its assistant to it in ComponentsExtensions.GetToolSelection, once.");
            }

            foreach (var component in components)
            {
                var selection = component.GetToolSelection(data);
                if (selection.Preselection is { } preselection)
                    Assert.That(settingNames, Does.Contain($"{preselection.GetType().Name}.{nameof(IToolPreselection.PreselectedToolIds)}"), $"{component} preselects tools, but no configuration plugin can manage them. Register PreselectedToolIds with ManagedConfiguration.Register.");

                if (selection.Visibility is { } visibility)
                    Assert.That(settingNames, Does.Contain($"{visibility.GetType().Name}.{nameof(IOptionalToolSelection.ShowToolSelection)}"), $"{component} may hide its tool selection, but no configuration plugin can manage that. Register ShowToolSelection with ManagedConfiguration.Register.");
            }
        }
    }

    private static ToolSelectionPlacement ExpectedPlacement(ToolComponents component) => component switch
    {
        _ when ALWAYS_VISIBLE.Contains(component) => ToolSelectionPlacement.ALWAYS_VISIBLE,
        _ when VISIBLE_BY_DEFAULT.Contains(component) || HIDDEN_BY_DEFAULT.Contains(component) => ToolSelectionPlacement.OPTIONAL,
        ToolComponents.BATCH_PROCESSING_ASSISTANT => ToolSelectionPlacement.OWN_FIELD,

        _ => ToolSelectionPlacement.NONE,
    };

    private static object? SettingsOf(ToolSelectionSettings selection, string settingName) => settingName.EndsWith($".{nameof(IOptionalToolSelection.ShowToolSelection)}", StringComparison.Ordinal)
        ? selection.Visibility
        : selection.Preselection;

    /// <summary>
    /// Lets a configuration plugin set a tool setting of the Legal Check assistant, as PluginConfiguration does.
    /// </summary>
    /// <param name="propertyName">The name of the setting in DataLegalCheck.</param>
    /// <param name="luaValue">The value as Lua code.</param>
    /// <param name="allowUserOverride">True when the plugin offers the value as an editable default instead of locking it.</param>
    private static async Task ProcessAsync(string propertyName, string luaValue, bool allowUserOverride)
    {
        var settingName = $"{nameof(DataLegalCheck)}.{propertyName}";
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        await state.DoStringAsync($$"""
                                    SETTINGS = {}
                                    SETTINGS["{{settingName}}"] = {{luaValue}}
                                    SETTINGS["{{settingName}}.AllowUserOverride"] = {{(allowUserOverride ? "true" : "false")}}
                                    """);

        if (!state.Environment["SETTINGS"].TryRead<LuaTable>(out var settingsTable))
            throw new InvalidOperationException("The settings of this test are not a Lua table.");

        var processed = propertyName is nameof(DataLegalCheck.ShowToolSelection)
            ? ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.ShowToolSelection, PLUGIN_ID, settingsTable, false)
            : ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectedToolIds, PLUGIN_ID, settingsTable, false, allowEditableDefault: true);

        if (!processed)
            throw new InvalidOperationException($"The plugin of this test could not set '{settingName}'.");
    }
}