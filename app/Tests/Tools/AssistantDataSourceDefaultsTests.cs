using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.RAG;

using Lua;
using Lua.Standard;

using ToolComponents = AIStudio.Tools.Components;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which data source options an assistant starts with, and whether it shows its data source selection.
/// </summary>
/// <remarks>
/// The sources count per option in this order: a locked preset of the organization, the user's own choice, an
/// editable preset of the organization, and the factory default. A preset for one assistant must leave the others
/// alone, and removing the plugin must hand the user's choice back. The managed state of each setting is static,
/// which is why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AssistantDataSourceDefaultsTests : ToolRegistryTestBase
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("4b9e2d17-6a83-4f5c-b1d0-7e3a9c5f2b86");

    private const string DATA_SOURCE_ID = "1f6c8e2a-0b4d-4a7e-9c35-d8e2f1a6b704";
    private const string OTHER_DATA_SOURCE_ID = "a3d5f7b9-2c4e-4f6a-8b1d-3e5f7a9c1b2d";

    private const ToolComponents ASSISTANT = ToolComponents.LEGAL_CHECK_ASSISTANT;
    private const ToolComponents OTHER_ASSISTANT = ToolComponents.TEXT_SUMMARIZER_ASSISTANT;

    [SetUp]
    public void SwitchOnThePreviewOfTheDataSources() => this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);

    [TearDown]
    public void ReleaseManagedSettings() => ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

    [Test]
    public void TheFactoryDefaultSwitchesTheDataSourcesOnOrOff()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ToolComponents.LEGAL_CHECK_ASSISTANT).DisableDataSources, Is.False, "The Legal Check switches data sources on as it ships.");
            Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ToolComponents.TRANSLATION_ASSISTANT).DisableDataSources, Is.True, "The Translation assistant offers data sources switched off.");
            Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ToolComponents.LOG_VIEWER_ASSISTANT).DisableDataSources, Is.True, "The Log Viewer offers no data sources.");
        }
    }

    /// <summary>
    /// Checks that the factory default takes everything but whether data sources are switched on from the chat.
    /// </summary>
    /// <remarks>
    /// Switched on alone searches nothing: somebody has to select data sources. Those preselected for new chats are the
    /// best guess, and an organization which preselected them there finds them in the assistants as well.
    /// </remarks>
    [Test]
    public void TheFactoryDefaultTakesThePreselectionOfTheChat()
    {
        var chat = this.SettingsManager.ConfigurationData.Chat;
        chat.PreselectedDataSourcesDisabled = true;
        chat.PreselectedDataSourceIds = [DATA_SOURCE_ID];
        chat.PreselectedDataSourcesAutomaticValidation = true;
        chat.PreselectedDataSourcesRetrievalMode = DataSourceRetrievalMode.EVERY_MESSAGE;

        var options = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.DisableDataSources, Is.False, "Whether data sources are on follows the assistant, not the chat.");
            Assert.That(options.PreselectedDataSourceIds, Is.EqualTo(new[] { DATA_SOURCE_ID }));
            Assert.That(options.AutomaticValidation, Is.True);
            Assert.That(options.RetrievalMode, Is.EqualTo(DataSourceRetrievalMode.EVERY_MESSAGE));
            Assert.That(options.IsEnabled(), Is.True);
        }
    }

    [Test]
    public void TheUsersChoiceWinsOverTheFactoryDefault()
    {
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, new() { DisableDataSources = true, PreselectedDataSourceIds = [DATA_SOURCE_ID] });

        var options = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.DisableDataSources, Is.True);
            Assert.That(options.PreselectedDataSourceIds, Is.EqualTo(new[] { DATA_SOURCE_ID }));
            Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(OTHER_ASSISTANT).DisableDataSources, Is.False, "Another assistant keeps its factory default.");
        }
    }

    [Test]
    public void ChangingTheOptionsOfARunLeavesTheSettingsAlone()
    {
        this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT).PreselectedDataSourceIds.Add(DATA_SOURCE_ID);

        Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT).PreselectedDataSourceIds, Is.Empty);
    }

    [Test]
    public async Task ALockedPresetWinsOverTheUsersChoice()
    {
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, new() { DisableDataSources = false, AutomaticValidation = true, PreselectedDataSourceIds = [OTHER_DATA_SOURCE_ID] });
        await ProcessAsync("PreselectedDataSourceIds", $"{{ \"{DATA_SOURCE_ID}\" }}", allowUserOverride: false);

        var options = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.PreselectedDataSourceIds, Is.EqualTo(new[] { DATA_SOURCE_ID }), "The organization fixed the data sources.");
            Assert.That(options.AutomaticValidation, Is.True, "An option the organization left alone stays the user's.");
            Assert.That(AssistantDataSourcePresets.Get(ASSISTANT).DataSourceIds.IsLocked, Is.True, "The selection shows the data sources locked.");
            Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(OTHER_ASSISTANT).PreselectedDataSourceIds, Is.Empty, "Another assistant keeps its factory default.");
        }
    }

    [Test]
    public async Task AnEditablePresetGivesWayToTheUsersChoice()
    {
        await ProcessAsync("PreselectedDataSourceIds", $"{{ \"{DATA_SOURCE_ID}\" }}", allowUserOverride: true);
        Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT).PreselectedDataSourceIds, Is.EqualTo(new[] { DATA_SOURCE_ID }), "Without an own choice, the organization's default counts, not the factory one.");

        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, new() { DisableDataSources = false, PreselectedDataSourceIds = [] });
        Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT).PreselectedDataSourceIds, Is.Empty, "The user chose to preselect nothing.");
    }

    /// <summary>
    /// Checks that changing one option in the settings leaves the other options to the defaults they followed.
    /// </summary>
    /// <remarks>
    /// Storing the whole options would freeze the data sources at what new chats preselected when the user changed
    /// something else, so a later change for new chats would no longer reach the assistant.
    /// </remarks>
    [Test]
    public void ChangingOneOptionLeavesTheOthersToTheirDefaults()
    {
        var chat = this.SettingsManager.ConfigurationData.Chat;
        chat.PreselectedDataSourceIds = [DATA_SOURCE_ID];

        var options = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);
        options.AutomaticValidation = true;
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, options);

        chat.PreselectedDataSourceIds = [OTHER_DATA_SOURCE_ID];
        var resolved = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(resolved.AutomaticValidation, Is.True, "The user changed this option.");
            Assert.That(resolved.PreselectedDataSourceIds, Is.EqualTo(new[] { OTHER_DATA_SOURCE_ID }), "The user never changed the data sources, so they still follow those of new chats.");
        }
    }

    /// <summary>
    /// Checks that a locked value never becomes the user's own choice.
    /// </summary>
    [Test]
    public async Task ALockedValueIsNotRecordedAsTheUsersChoice()
    {
        await ProcessAsync("PreselectedDataSourceIds", $"{{ \"{DATA_SOURCE_ID}\" }}", allowUserOverride: false);

        var options = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);
        options.AutomaticValidation = true;
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, options);

        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());
        var resolved = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(resolved.PreselectedDataSourceIds, Is.Empty, "Without the lock, the data sources follow those of new chats again, not the former lock.");
            Assert.That(resolved.AutomaticValidation, Is.True, "The option the user changed stays.");
        }
    }

    [Test]
    public void ChangingAnOptionBackKeepsItAsTheUsersChoice()
    {
        var options = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);
        options.DisableDataSources = true;
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, options);

        options = this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT);
        options.DisableDataSources = false;
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, options);

        Assert.That(this.SettingsManager.ConfigurationData.AssistantDataSources.ChoicesByComponent[ASSISTANT.ToString()].DisableDataSources, Is.False, "The user chose this value, even though it equals the factory default.");
    }

    [Test]
    public async Task ALockedPresetCanSwitchTheDataSourcesOff()
    {
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, new() { DisableDataSources = false, PreselectedDataSourceIds = [DATA_SOURCE_ID] });
        await ProcessAsync("PreselectedDataSourcesDisabled", "true", allowUserOverride: false);

        Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT).IsEnabled(), Is.False);
    }

    /// <summary>
    /// Checks that options which came back from a draft get the values the organization locked meanwhile.
    /// </summary>
    [Test]
    public async Task OptionsOfADraftGetTheLockedValues()
    {
        var optionsOfTheDraft = new DataSourceOptions { DisableDataSources = false, AutomaticValidation = true, PreselectedDataSourceIds = [OTHER_DATA_SOURCE_ID] };
        await ProcessAsync("PreselectedDataSourceIds", $"{{ \"{DATA_SOURCE_ID}\" }}", allowUserOverride: false);

        var options = AssistantDataSourceDefaults.WithLockedValues(optionsOfTheDraft, AssistantDataSourcePresets.Get(ASSISTANT));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.PreselectedDataSourceIds, Is.EqualTo(new[] { DATA_SOURCE_ID }));
            Assert.That(options.AutomaticValidation, Is.True, "An option the organization left alone stays as it was.");
            Assert.That(optionsOfTheDraft.PreselectedDataSourceIds, Is.EqualTo(new[] { OTHER_DATA_SOURCE_ID }), "The options of the draft stay untouched.");
        }
    }

    [Test]
    public async Task RemovingThePluginHandsTheChoiceBack()
    {
        this.SettingsManager.SetAssistantDataSourceOptions(ASSISTANT, new() { DisableDataSources = false, PreselectedDataSourceIds = [OTHER_DATA_SOURCE_ID] });
        await ProcessAsync("PreselectedDataSourceIds", $"{{ \"{DATA_SOURCE_ID}\" }}", allowUserOverride: false);

        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Assert.That(this.SettingsManager.GetAssistantDataSourceOptions(ASSISTANT).PreselectedDataSourceIds, Is.EqualTo(new[] { OTHER_DATA_SOURCE_ID }), "The user's own choice was never touched.");
    }

    [Test]
    public void AnAssistantWithDataSourcesShowsItsSelection()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.IsDataSourceSelectionVisible(ASSISTANT), Is.True);
            Assert.That(this.SettingsManager.IsDataSourceSelectionVisible(ToolComponents.TRANSLATION_ASSISTANT), Is.True, "Switched off, the data sources are still offered.");
            Assert.That(this.SettingsManager.IsDataSourceSelectionVisible(ToolComponents.LOG_VIEWER_ASSISTANT), Is.False);
        }
    }

    [Test]
    public void WithoutThePreviewNoAssistantShowsItsSelection()
    {
        this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Remove(PreviewFeatures.PRE_RAG_2024);

        Assert.That(this.SettingsManager.IsDataSourceSelectionVisible(ASSISTANT), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task TheOrganizationCanHideTheSelection(bool allowUserOverride)
    {
        await ProcessAsync("ShowDataSourceSelection", "false", allowUserOverride);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.IsDataSourceSelectionVisible(ASSISTANT), Is.False, "Whether an assistant offers data sources is the organization's to decide.");
            Assert.That(this.SettingsManager.IsDataSourceSelectionVisible(OTHER_ASSISTANT), Is.True, "Another assistant still shows its selection.");
        }
    }

    /// <summary>
    /// Lets a configuration plugin set a data source setting of the Legal Check, as PluginConfiguration does.
    /// </summary>
    /// <param name="propertyName">The name of the setting within DataLegalCheck.</param>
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

        var processed = propertyName switch
        {
            nameof(DataLegalCheck.ShowDataSourceSelection) => ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.ShowDataSourceSelection, PLUGIN_ID, settingsTable, false),
            nameof(DataLegalCheck.PreselectedDataSourcesDisabled) => ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectedDataSourcesDisabled, PLUGIN_ID, settingsTable, false),
            nameof(DataLegalCheck.PreselectedDataSourceIds) => ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectedDataSourceIds, PLUGIN_ID, settingsTable, false),
            _ => throw new ArgumentOutOfRangeException(nameof(propertyName), propertyName, "This test does not set that setting."),
        };

        if (!processed)
            throw new InvalidOperationException($"The plugin of this test could not set '{settingName}'.");
    }
}