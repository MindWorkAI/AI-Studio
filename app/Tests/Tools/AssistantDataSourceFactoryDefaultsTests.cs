using AIStudio.Tools.RAG;

using ToolComponents = AIStudio.Tools.Components;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which assistants offer data sources as AI Studio ships it, and with which default.
/// </summary>
/// <remarks>
/// The table decides where Semantic Search can be offered at all and which assistants show a data source selection,
/// so an assistant which drops out by mistake quietly loses its data sources.
/// </remarks>
[TestFixture]
public sealed class AssistantDataSourceFactoryDefaultsTests
{
    private static readonly ToolComponents[] SWITCHED_ON =
    [
        ToolComponents.DOCUMENT_ANALYSIS_ASSISTANT, ToolComponents.LEGAL_CHECK_ASSISTANT, ToolComponents.TEXT_SUMMARIZER_ASSISTANT,
        ToolComponents.EMAIL_ASSISTANT, ToolComponents.AGENDA_ASSISTANT, ToolComponents.SWOT_ANALYSIS_ASSISTANT,
        ToolComponents.MY_TASKS_ASSISTANT, ToolComponents.SLIDE_BUILDER_ASSISTANT, ToolComponents.PROMPT_OPTIMIZER_ASSISTANT,
        ToolComponents.DYNAMIC_ASSISTANT, ToolComponents.BATCH_PROCESSING_ASSISTANT, ToolComponents.BEYOND_FACTS_LAB_ASSISTANT,
        ToolComponents.META_ASSISTANT, ToolComponents.MODEL_COMPARISON_ASSISTANT,
    ];

    private static readonly ToolComponents[] SWITCHED_OFF =
    [
        ToolComponents.JOB_POSTING_ASSISTANT, ToolComponents.CODING_ASSISTANT, ToolComponents.TRANSLATION_ASSISTANT,
        ToolComponents.GRAMMAR_SPELLING_ASSISTANT, ToolComponents.REWRITE_ASSISTANT, ToolComponents.SYNONYMS_ASSISTANT,
        ToolComponents.ICON_FINDER_ASSISTANT,
    ];

    private static readonly ToolComponents[] NOT_SUPPORTED =
    [
        ToolComponents.BIAS_DAY_ASSISTANT, ToolComponents.LOG_VIEWER_ASSISTANT, ToolComponents.I18N_ASSISTANT,
        ToolComponents.ERI_ASSISTANT, ToolComponents.VISUAL_BRIEFING_ASSISTANT,
    ];

    [Test]
    public void TheShippedTableSwitchesDataSourcesOnWhereTasksRestOnDocuments()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var component in SWITCHED_ON)
                Assert.That(AssistantDataSourceFactoryDefaults.Get(component), Is.EqualTo(AssistantDataSourceFactoryDefault.ON), component.ToString());
        }
    }

    [Test]
    public void TheShippedTableOffersDataSourcesSwitchedOffWhereAssistantsWorkOnAGivenText()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var component in SWITCHED_OFF)
                Assert.That(AssistantDataSourceFactoryDefaults.Get(component), Is.EqualTo(AssistantDataSourceFactoryDefault.OFF), component.ToString());
        }
    }

    [Test]
    public void AssistantsWhoseRequestsDoNotFitOfferNoDataSources()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var component in NOT_SUPPORTED)
                Assert.That(AssistantDataSourceFactoryDefaults.IsSupported(component), Is.False, component.ToString());
        }
    }

    [Test]
    public void TheChatKeepsItsOwnDataSourceDefaults()
    {
        Assert.That(AssistantDataSourceFactoryDefaults.IsSupported(ToolComponents.CHAT), Is.False, "The chat has data source defaults of its own, see DataChat.");
    }

    [Test]
    public void TheSupportedComponentsAreExactlyThoseSwitchedOnOrOff()
    {
        Assert.That(AssistantDataSourceFactoryDefaults.SupportedComponents, Is.EquivalentTo(SWITCHED_ON.Concat(SWITCHED_OFF)));
    }
}