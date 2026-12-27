using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Microsoft.Extensions.Logging.Abstractions;

using Version = AIStudio.Settings.Version;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks the migration of the settings to version V8, which moved the tool selection of each component from
/// the settings of the tools into the settings of the component.
/// </summary>
/// <remarks>
/// Version V7 kept two lists for all components: the tools each one preselects, and the components which show
/// their selection. Since version V8, both are settings of the component, which configuration plugins manage
/// like every other setting of an assistant.
/// </remarks>
[TestFixture]
public sealed class SettingsMigrationV8Tests
{
    private const string V7_SETTINGS = """
        {
          "Version": "V7",
          "Tools": {
            "Settings": { "web_search": { "instance": "https://search.example.org" } },
            "DefaultToolIdsByComponent": {
              "CHAT": [ "web_search" ],
              "LEGAL_CHECK_ASSISTANT": [ "web_search", "read_web_page" ],
              "BATCH_PROCESSING_ASSISTANT": [ "semantic_search" ]
            },
            "VisibleToolSelectionComponents": [ "TRANSLATION_ASSISTANT", "SYNONYMS_ASSISTANT" ],
            "EnableTools": false,
            "ToolApprovalMode": "ASK_FOR_EVERY_TOOL",
            "AllowApprovingToolsForWholeChat": false,
            "DisabledToolIds": [ "read_web_page" ],
            "UserDisabledToolIds": [ "semantic_search" ],
            "LockedToolSettings": { "web_search.instance": "https://search.example.org" }
          },
          "LegalCheck": { "PreselectedProvider": "legal" }
        }
        """;

    [Test]
    public void ASelectionTheUserShowedStaysVisible()
    {
        var settings = Migrate(Version.V7, V7_SETTINGS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Version, Is.EqualTo(Version.V8));
            Assert.That(settings.Translation.ShowToolSelection, Is.True, "Hidden out of the box, but the user showed it.");
            Assert.That(settings.Synonyms.ShowToolSelection, Is.True, "Hidden out of the box, but the user showed it.");
        }
    }

    /// <summary>
    /// Version V7 cannot tell a selection the user hid from one nobody ever touched, so every hidden selection takes
    /// the default of its component.
    /// </summary>
    [Test]
    public void AHiddenSelectionTakesTheDefaultOfItsComponent()
    {
        var settings = Migrate(Version.V7, V7_SETTINGS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.LegalCheck.ShowToolSelection, Is.True, "The Legal Check assistant shows its selection out of the box.");
            Assert.That(settings.TextSummarizer.ShowToolSelection, Is.False, "The Text Summarizer works on a given text and hides it.");
            Assert.That(settings.GrammarSpelling.ShowToolSelection, Is.False);
        }
    }

    [Test]
    public void ThePreselectedToolsMoveIntoTheSettingsOfTheirComponents()
    {
        var settings = Migrate(Version.V7, V7_SETTINGS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Chat.PreselectedToolIds, Is.EquivalentTo(new[] { "web_search" }));
            Assert.That(settings.LegalCheck.PreselectedToolIds, Is.EquivalentTo(new[] { "web_search", "read_web_page" }), "A tool switched off stays in the selection, so it comes back when switched on again.");
            Assert.That(settings.BatchProcessing.PreselectedToolIds, Is.EquivalentTo(new[] { "semantic_search" }), "The Batch Processing assistant chooses its tools in a field of its own.");
            Assert.That(settings.Agenda.PreselectedToolIds, Is.Empty);
            Assert.That(settings.LegalCheck.PreselectedProvider, Is.EqualTo("legal"), "The other settings of the assistant keep their values.");
        }
    }

    [Test]
    public void TheOtherSettingsOfTheToolsKeepTheirValues()
    {
        var tools = Migrate(Version.V7, V7_SETTINGS).Tools;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tools.Settings["web_search"]["instance"], Is.EqualTo("https://search.example.org"));
            Assert.That(tools.EnableTools, Is.False);
            Assert.That(tools.ToolApprovalMode, Is.EqualTo(ToolApprovalMode.ASK_FOR_EVERY_TOOL));
            Assert.That(tools.AllowApprovingToolsForWholeChat, Is.False);
            Assert.That(tools.DisabledToolIds, Is.EquivalentTo(new[] { "read_web_page" }));
            Assert.That(tools.UserDisabledToolIds, Is.EquivalentTo(new[] { "semantic_search" }));
            Assert.That(tools.LockedToolSettings["web_search.instance"], Is.EqualTo("https://search.example.org"));
        }
    }

    /// <summary>
    /// A component which has no such setting loses what version V7 kept for it, and the migration goes on with the
    /// others.
    /// </summary>
    /// <remarks>
    /// A visible selection of the chat or the batch processing never meant anything, since neither could hide its
    /// tools in version V7, so the migration drops it without a warning. Only an unknown component gets one.
    /// </remarks>
    [Test]
    public void ASelectionWithoutASettingOfItsComponentIsDropped()
    {
        const string SETTINGS = """
            {
              "Version": "V7",
              "Tools": {
                "DefaultToolIdsByComponent": {
                  "NO_SUCH_COMPONENT": [ "web_search" ],
                  "DOCUMENT_ANALYSIS_ASSISTANT": [ "web_search" ],
                  "AGENDA_ASSISTANT": [ "web_search" ]
                },
                "VisibleToolSelectionComponents": [ "NO_SUCH_COMPONENT", "CHAT", "BATCH_PROCESSING_ASSISTANT", "I18N_ASSISTANT" ]
              }
            }
            """;

        var settings = Migrate(Version.V7, SETTINGS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Version, Is.EqualTo(Version.V8));
            Assert.That(settings.Agenda.PreselectedToolIds, Is.EquivalentTo(new[] { "web_search" }));
            Assert.That(settings.I18N.ShowToolSelection, Is.True);
            Assert.That(settings.Chat.PreselectedToolIds, Is.Empty);
        }
    }

    [Test]
    public void TheStoredSettingsKeepTheToolSelectionInTheirComponents()
    {
        var stored = JsonSerializer.SerializeToNode(Migrate(Version.V7, V7_SETTINGS), SettingsManager.JSON_OPTIONS)!.AsObject();
        var tools = stored["Tools"]!.AsObject();
        var legalCheck = stored["LegalCheck"]!.AsObject();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored["Version"]!.GetValue<string>(), Is.EqualTo(nameof(Version.V8)));
            Assert.That(tools.ContainsKey("DefaultToolIdsByComponent"), Is.False);
            Assert.That(tools.ContainsKey("VisibleToolSelectionComponents"), Is.False);
            Assert.That(legalCheck["ShowToolSelection"]!.GetValue<bool>(), Is.True);
            Assert.That(legalCheck["PreselectedToolIds"]!.AsArray().Select(toolId => toolId!.GetValue<string>()), Is.EquivalentTo(new[] { "web_search", "read_web_page" }));
        }
    }

    /// <summary>
    /// Settings of version V6 pass every step up to V8, and their tool selection arrives in the settings of the components.
    /// </summary>
    [Test]
    public void SettingsOfVersionV6ArriveWithTheToolSelectionInTheirComponents()
    {
        const string V6_SETTINGS = """
            {
              "Version": "V6",
              "Tools": {
                "DefaultToolIdsByComponent": { "EMAIL_ASSISTANT": [ "web_search" ] },
                "VisibleToolSelectionComponents": [ "REWRITE_ASSISTANT" ]
              }
            }
            """;

        var settings = Migrate(Version.V6, V6_SETTINGS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Version, Is.EqualTo(Version.V8));
            Assert.That(settings.EMail.PreselectedToolIds, Is.EquivalentTo(new[] { "web_search" }));
            Assert.That(settings.RewriteImprove.ShowToolSelection, Is.True);
        }
    }

    private static Data Migrate(Version version, string settingsJson) => SettingsMigrations.Migrate(NullLogger<SettingsManager>.Instance, version, settingsJson, SettingsManager.JSON_OPTIONS);
}