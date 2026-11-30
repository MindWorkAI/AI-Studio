using AIStudio.Tools.ToolCallingSystem;

using ToolComponents = AIStudio.Tools.Components;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that the tool selection of a component follows the user's own choice first and the factory default otherwise.
/// </summary>
/// <remarks>
/// The table AI Studio ships preselects no tool, so these tests replace it with entries of their
/// own. A user who once chose must keep that choice even when a later version ships another
/// default, and a factory tool which could not run must never appear as selected.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSelectionFactoryDefaultsTests : ToolRegistryTestBase
{
    private const string OTHER_TOOL_ID = "other_tool";
    private const ToolComponents ASSISTANT = ToolComponents.LEGAL_CHECK_ASSISTANT;

    private Func<ToolComponents, ToolSelectionFactoryDefault> previousLookup = null!;

    [SetUp]
    public void RememberFactoryDefaults() => this.previousLookup = ToolSelectionFactoryDefaults.Lookup;

    [TearDown]
    public void RestoreFactoryDefaults() => ToolSelectionFactoryDefaults.Lookup = this.previousLookup;

    private static void ShipFactoryDefault(bool isVisible, bool isAlwaysVisible = false, params string[] toolIds) =>
        ToolSelectionFactoryDefaults.Lookup = component => component is ASSISTANT
            ? new(isVisible, isAlwaysVisible, toolIds.ToHashSet(StringComparer.Ordinal))
            : new(false, false, new HashSet<string>());

    [Test]
    public void TheShippedTableKeepsTheSelectionVisibleWhereItAlwaysWas()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var component in new[] { ToolComponents.CHAT, ToolComponents.CODING_ASSISTANT, ToolComponents.SLIDE_BUILDER_ASSISTANT })
                Assert.That(ToolSelectionFactoryDefaults.Get(component).IsAlwaysVisible, Is.True, component.ToString());

            foreach (var component in Enum.GetValues<ToolComponents>())
                Assert.That(ToolSelectionFactoryDefaults.Get(component).ToolIds, Is.Empty, $"{component}: no tool is preselected by default.");
        }
    }

    [Test]
    public void TheShippedTableShowsTheSelectionWhereToolsMayHelp()
    {
        var visible = new[]
        {
            ToolComponents.META_ASSISTANT, ToolComponents.SYNONYMS_ASSISTANT, ToolComponents.EMAIL_ASSISTANT,
            ToolComponents.SWOT_ANALYSIS_ASSISTANT, ToolComponents.MY_TASKS_ASSISTANT, ToolComponents.AGENDA_ASSISTANT,
            ToolComponents.JOB_POSTING_ASSISTANT, ToolComponents.LEGAL_CHECK_ASSISTANT, ToolComponents.ICON_FINDER_ASSISTANT,
        };

        var hidden = new[]
        {
            ToolComponents.TRANSLATION_ASSISTANT, ToolComponents.TEXT_SUMMARIZER_ASSISTANT, ToolComponents.GRAMMAR_SPELLING_ASSISTANT,
            ToolComponents.REWRITE_ASSISTANT, ToolComponents.BIAS_DAY_ASSISTANT, ToolComponents.I18N_ASSISTANT,
        };

        using (Assert.EnterMultipleScope())
        {
            foreach (var component in visible)
                Assert.That(ToolSelectionFactoryDefaults.Get(component), Has.Property(nameof(ToolSelectionFactoryDefault.IsVisible)).True.And.Property(nameof(ToolSelectionFactoryDefault.IsAlwaysVisible)).False, component.ToString());

            foreach (var component in hidden)
                Assert.That(ToolSelectionFactoryDefaults.Get(component).IsVisible, Is.False, component.ToString());
        }
    }

    [Test]
    public void WithoutAnOwnChoiceTheFactoryDefaultDecidesTheVisibility()
    {
        ShipFactoryDefault(isVisible: true);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.True);

        ShipFactoryDefault(isVisible: false);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False);
    }

    [Test]
    public void AnOwnChoiceOfVisibilitySurvivesAChangedFactoryDefault()
    {
        ShipFactoryDefault(isVisible: true);
        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, false);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.False, "Hidden by the user although shipped visible.");

        ShipFactoryDefault(isVisible: false);
        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, true);
        Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.True, "Shown by the user although shipped hidden.");

        ShipFactoryDefault(isVisible: true);
        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, false);
        ShipFactoryDefault(isVisible: false);
        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.ConfigurationData.Tools.VisibleToolSelectionComponents, Does.Contain(ASSISTANT.ToString()));
            Assert.That(this.SettingsManager.ConfigurationData.Tools.HiddenToolSelectionComponents, Does.Not.Contain(ASSISTANT.ToString()), "A component is never both.");
        }
    }

    [Test]
    public void AnAlwaysVisibleSelectionCannotBeHidden()
    {
        ShipFactoryDefault(isVisible: true, isAlwaysVisible: true);
        this.SettingsManager.SetToolSelectionVisibility(ASSISTANT, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.SettingsManager.IsToolSelectionVisible(ASSISTANT), Is.True);
            Assert.That(this.SettingsManager.ConfigurationData.Tools.HiddenToolSelectionComponents, Is.Empty, "Nothing to store.");
        }
    }

    [Test]
    public void WithoutAnOwnChoiceTheFactoryToolsArePreselected()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        ShipFactoryDefault(true, false, TOOL_ID);

        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { TOOL_ID }));
    }

    [Test]
    public void AnOwnChoiceOfToolsSurvivesAChangedFactoryDefault()
    {
        var registry = this.CreateRegistry(new TestTool(Definition()), new TestTool(Definition(OTHER_TOOL_ID)));
        this.SettingsManager.ConfigurationData.Tools.DefaultToolIdsByComponent[ASSISTANT.ToString()] = [];

        ShipFactoryDefault(true, false, TOOL_ID);
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.Empty, "The user chose to preselect nothing.");

        this.SettingsManager.ConfigurationData.Tools.DefaultToolIdsByComponent[ASSISTANT.ToString()] = [OTHER_TOOL_ID];
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { OTHER_TOOL_ID }));
    }

    [Test]
    public void AFactoryToolWhichCannotRunIsNotPreselected()
    {
        var unavailableTool = new TestTool(Definition(OTHER_TOOL_ID)) { IsAvailable = false };
        var registry = this.CreateRegistry(new TestTool(Definition()), unavailableTool);
        ShipFactoryDefault(true, false, TOOL_ID, OTHER_TOOL_ID);

        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.EquivalentTo(new[] { TOOL_ID }), "Its preview is off.");

        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Add(TOOL_ID);
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.Empty, "The organization switched it off.");

        this.SettingsManager.ConfigurationData.Tools.DisabledToolIds.Clear();
        registry.SetSwitchedOffByUser(TOOL_ID, true);
        Assert.That(registry.GetDefaultToolIds(ASSISTANT), Is.Empty, "The user switched it off.");
    }
}