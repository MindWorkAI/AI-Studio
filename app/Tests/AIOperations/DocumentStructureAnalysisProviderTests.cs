using AIStudio.AIOperations;
using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which model analyzes a Word template before an export fills it.
/// </summary>
/// <remarks>
/// A model picked for the analysis analyzes when it may; otherwise the model which wrote the content to export,
/// then the app-wide default. The minimum confidence of the analysis applies to all of them, since templates of
/// organizations may be confidential themselves. Every test configures at least two providers, since a single one
/// is the app-wide default whatever the settings name.
/// </remarks>
[TestFixture]
public sealed class DocumentStructureAnalysisProviderTests
{
    private const string AUTHOR_PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    private const string OWN_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";
    private const string DEFAULT_PROVIDER_ID = "33333333-3333-3333-3333-333333333333";

    private SettingsManager settingsManager = null!;

    [SetUp]
    public void CreateSettings()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.AddProvider(AUTHOR_PROVIDER_ID, LLMProviders.OPEN_AI);
        this.AddProvider(OWN_PROVIDER_ID, LLMProviders.MISTRAL);
        this.AddProvider(DEFAULT_PROVIDER_ID, LLMProviders.SELF_HOSTED);
        this.settingsManager.ConfigurationData.App.PreselectedProvider = DEFAULT_PROVIDER_ID;
    }

    [Test]
    public void WithoutAModelOfItsOwnTheModelWhichWroteTheContentAnalyzes()
    {
        var choice = this.Choose(AUTHOR_PROVIDER_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(AUTHOR_PROVIDER_ID));
            Assert.That(choice.PreferredIssue, Is.EqualTo(AIOperationProviderIssue.NOT_SET));
        }
    }

    [Test]
    public void AModelPickedForTheAnalysisAnalyzes()
    {
        this.settingsManager.ConfigurationData.DocumentStructureAnalysis.PreselectedProvider = OWN_PROVIDER_ID;

        var choice = this.Choose(AUTHOR_PROVIDER_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(OWN_PROVIDER_ID));
            Assert.That(choice.UsesFallback, Is.False);
        }
    }

    [Test]
    public void WithoutAModelWhichWroteTheContentTheAppDefaultAnalyzes()
    {
        Assert.That(this.Choose(null).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
    }

    /// <summary>
    /// Checks that the minimum confidence of the analysis rules out the fallbacks as well.
    /// </summary>
    /// <remarks>
    /// Under TRUST_ALL, a cloud provider reaches MEDIUM and a self-hosted one HIGH, so a minimum of HIGH leaves
    /// only the self-hosted default.
    /// </remarks>
    [Test]
    public void TheMinimumOfTheAnalysisRulesOutTheFallbacksToo()
    {
        this.settingsManager.ConfigurationData.DocumentStructureAnalysis.MinimumProviderConfidence = ConfidenceLevel.HIGH;

        Assert.That(this.Choose(AUTHOR_PROVIDER_ID).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID), "The model which wrote the content stays below the minimum, so the self-hosted default analyzes.");
    }

    private AIOperationProviderChoice Choose(string? authorProviderId)
    {
        var resolver = new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance);
        return resolver.Preview(DocumentStructureAnalysisOperation.GetProviderSettings(this.settingsManager), ConfidenceLevel.NONE, DocumentTemplateStructureService.GetProviderOptions(authorProviderId, this.settingsManager));
    }

    private void AddProvider(string id, LLMProviders llmProvider)
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Add(new AIStudio.Settings.Provider((uint)providers.Count + 1, id, $"Instance {providers.Count + 1}", llmProvider, new("test-model", null), IsSelfHosted: llmProvider is LLMProviders.SELF_HOSTED));
    }
}