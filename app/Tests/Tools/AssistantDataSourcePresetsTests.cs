using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.RAG;

using ToolComponents = AIStudio.Tools.Components;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that every data source setting of an assistant reaches its component through AssistantDataSourcePresets.
/// </summary>
/// <remarks>
/// ManagedSettingsCoverageTests makes sure that a configuration plugin can set the data source settings of each data
/// class, but not that AssistantDataSourcePresets maps them to a component. Without that mapping, the plugin's value
/// is stored and locked, plugin.lua documents its key, and still the assistant ignores it. The managed state of each
/// setting is static, which is why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AssistantDataSourcePresetsTests : ToolRegistryTestBase
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("8d2f6a41-3c95-4b7e-9e10-6a4c2b8f5d73");

    private static readonly string[] SUFFIXES =
    [
        $".{nameof(IAssistantDataSourceSettings.ShowDataSourceSelection)}",
        $".{nameof(IAssistantDataSourceSettings.PreselectedDataSourcesDisabled)}",
        $".{nameof(IAssistantDataSourceSettings.PreselectedDataSourcesAutomaticSelection)}",
        $".{nameof(IAssistantDataSourceSettings.PreselectedDataSourcesAutomaticValidation)}",
        $".{nameof(IAssistantDataSourceSettings.PreselectedDataSourcesRetrievalMode)}",
        $".{nameof(IAssistantDataSourceSettings.PreselectedDataSourceIds)}",
    ];

    [TearDown]
    public void ReleaseManagedSettings() => ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

    [Test]
    public void EveryDataSourceSettingOfAnAssistantReachesExactlyOneComponent()
    {
        // The chat names its data source settings alike, but they belong to its own defaults, see DataChat:
        var settings = ManagedConfiguration.RegisteredSettings
            .Where(setting => !setting.SettingName.StartsWith($"{nameof(DataChat)}.", StringComparison.Ordinal))
            .Where(setting => SUFFIXES.Any(suffix => setting.SettingName.EndsWith(suffix, StringComparison.Ordinal)))
            .OrderBy(setting => setting.SettingName, StringComparer.Ordinal)
            .ToList();

        var components = Enum.GetValues<ToolComponents>();
        var reachedBySuffix = SUFFIXES.ToDictionary(suffix => suffix, _ => new HashSet<ToolComponents>(), StringComparer.Ordinal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Select(setting => setting.SettingName), Does.Contain("DataLegalCheck.PreselectedDataSourceIds"), "No data source setting of an assistant is registered, so this test would check nothing.");

            foreach (var setting in settings)
            {
                var suffix = SUFFIXES.First(candidate => setting.SettingName.EndsWith(candidate, StringComparison.Ordinal));
                setting.LockConfiguration(PLUGIN_ID);

                var reachedComponents = components.Where(component => IsLocked(AssistantDataSourcePresets.Get(component), suffix)).ToList();

                setting.ResetLockedConfiguration();
                reachedBySuffix[suffix].UnionWith(reachedComponents);

                Assert.That(reachedComponents, Has.Count.EqualTo(1), $"The setting '{setting.SettingName}' reaches the components [{string.Join(", ", reachedComponents)}]. Map its data class to its component in AssistantDataSourcePresets, once.");
            }

            foreach (var component in AssistantDataSourceFactoryDefaults.SupportedComponents)
            {
                foreach (var suffix in SUFFIXES)
                    Assert.That(reachedBySuffix[suffix], Does.Contain(component), $"{component} offers data sources, but no configuration plugin can preset '{suffix[1..]}' for it. Let its data class implement IAssistantDataSourceSettings, process it in PluginConfiguration, and map it in AssistantDataSourcePresets.");
            }
        }
    }

    [Test]
    public void AComponentWithoutDataSourcesHasNoPresets()
    {
        Assert.That(AssistantDataSourcePresets.Get(ToolComponents.LOG_VIEWER_ASSISTANT), Is.SameAs(AssistantDataSourcePresetSet.NONE));
    }

    private static bool IsLocked(AssistantDataSourcePresetSet presets, string suffix) => suffix switch
    {
        _ when suffix.EndsWith(nameof(IAssistantDataSourceSettings.ShowDataSourceSelection), StringComparison.Ordinal) => presets.ShowSelection.IsLocked,
        _ when suffix.EndsWith(nameof(IAssistantDataSourceSettings.PreselectedDataSourcesDisabled), StringComparison.Ordinal) => presets.Disabled.IsLocked,
        _ when suffix.EndsWith(nameof(IAssistantDataSourceSettings.PreselectedDataSourcesAutomaticSelection), StringComparison.Ordinal) => presets.AutomaticSelection.IsLocked,
        _ when suffix.EndsWith(nameof(IAssistantDataSourceSettings.PreselectedDataSourcesAutomaticValidation), StringComparison.Ordinal) => presets.AutomaticValidation.IsLocked,
        _ when suffix.EndsWith(nameof(IAssistantDataSourceSettings.PreselectedDataSourcesRetrievalMode), StringComparison.Ordinal) => presets.RetrievalMode.IsLocked,
        _ => presets.DataSourceIds.IsLocked,
    };
}