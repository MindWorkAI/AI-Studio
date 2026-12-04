using AIStudio.AIOperations;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.DocumentTemplateFilling;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which model fills a Word template with the content of an export.
/// </summary>
/// <remarks>
/// A model picked for filling fills when it may; otherwise the model selected in the chat or assistant of the content,
/// then the app-wide default. The minimum confidence of filling applies to all of them, and so does what the content
/// demands, e.g., the data security of a data source of the chat which wrote it. Whether a model may see the content is decided through
/// Program.SERVICE_PROVIDER, as in the app, see ChatRestrictionsExtensions.IsLLMProviderAllowed. Every test
/// configures at least two providers, since a single one is the app-wide default whatever the settings name.
/// </remarks>
[TestFixture]
public sealed class DocumentTemplateFillingProviderTests
{
    private const string SOURCE_PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    private const string OWN_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";
    private const string DEFAULT_PROVIDER_ID = "33333333-3333-3333-3333-333333333333";

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateApplicationState()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    [Test]
    public void WithoutAModelOfItsOwnTheModelOfTheChatFills()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);

        var choice = this.Choose(SOURCE_PROVIDER_ID, ChatRestrictions.NONE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(SOURCE_PROVIDER_ID));
            Assert.That(choice.PreferredIssue, Is.EqualTo(AIOperationProviderIssue.NOT_SET));
        }
    }

    [Test]
    public void AModelPickedForFillingFills()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.PreselectedProvider = OWN_PROVIDER_ID;

        var choice = this.Choose(SOURCE_PROVIDER_ID, ChatRestrictions.NONE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(OWN_PROVIDER_ID));
            Assert.That(choice.UsesFallback, Is.False);
        }
    }

    [Test]
    public void WithoutAModelOfTheChatTheAppDefaultFills()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);

        Assert.That(this.Choose(null, ChatRestrictions.NONE).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
    }

    /// <summary>
    /// Checks that the minimum confidence of filling rules out the fallbacks as well.
    /// </summary>
    /// <remarks>
    /// Under TRUST_ALL, a cloud provider reaches MEDIUM and a self-hosted one HIGH, so a minimum of HIGH leaves only
    /// the self-hosted default.
    /// </remarks>
    [Test]
    public void TheMinimumOfFillingRulesOutTheFallbacksToo()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.MinimumProviderConfidence = ConfidenceLevel.HIGH;

        Assert.That(this.Choose(SOURCE_PROVIDER_ID, ChatRestrictions.NONE).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID), "The model of the chat stays below the minimum, so the self-hosted default fills.");
    }

    [Test]
    public void ContentForSelfHostedModelsKeepsAPickedCloudModelOut()
    {
        this.AddProviders(LLMProviders.SELF_HOSTED, LLMProviders.OPEN_AI, LLMProviders.MISTRAL);
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.PreselectedProvider = OWN_PROVIDER_ID;

        var choice = this.Choose(SOURCE_PROVIDER_ID, ForSelfHostedModels());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(SOURCE_PROVIDER_ID), "The self-hosted model of the chat fills instead.");
            Assert.That(choice.PreferredIssue, Is.EqualTo(AIOperationProviderIssue.NOT_ALLOWED_FOR_CONTENT));
        }
    }

    [Test]
    public void ContentForSelfHostedModelsReachesNoCloudModelAtAll()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.OPEN_AI);

        var choice = this.Choose(null, ForSelfHostedModels());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.HasProvider, Is.False, "Then the export writes the content without filling the template.");
            Assert.That(choice.FallbackIssue, Is.EqualTo(AIOperationProviderIssue.NOT_ALLOWED_FOR_CONTENT));
        }
    }

    /// <summary>
    /// Checks that the minimum confidence of the analysis rules out the models below it once the AI analyzed the template.
    /// </summary>
    /// <remarks>
    /// The prompt of such a template carries its labels and sample texts, which the organization keeps from providers
    /// below the minimum of the analysis. Under TRUST_ALL, only the self-hosted default reaches HIGH.
    /// </remarks>
    [Test]
    public void TheMinimumOfTheAnalysisRulesOutTheModelsBelowItWhenTheAIAnalyzedTheTemplate()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.PreselectedProvider = OWN_PROVIDER_ID;
        this.settingsManager.ConfigurationData.DocumentStructureAnalysis.MinimumProviderConfidence = ConfidenceLevel.HIGH;

        var choice = this.Choose(SOURCE_PROVIDER_ID, this.RestrictionsOf(isPrepared: false));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID), "Neither the model picked for filling nor the model of the chat reaches the minimum of the analysis.");
            Assert.That(choice.UsesFallback, Is.True);
        }
    }

    /// <summary>
    /// Checks that a prepared template leaves the minimum confidence of the analysis out.
    /// </summary>
    /// <remarks>
    /// Its prompt carries only the names of its placeholders and the descriptions of the catalog, no text of the template.
    /// </remarks>
    [Test]
    public void APreparedTemplateLeavesTheMinimumOfTheAnalysisOut()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.PreselectedProvider = OWN_PROVIDER_ID;
        this.settingsManager.ConfigurationData.DocumentStructureAnalysis.MinimumProviderConfidence = ConfidenceLevel.HIGH;

        var restrictions = this.RestrictionsOf(isPrepared: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.LOW), "Only what the content demands.");
            Assert.That(this.Choose(SOURCE_PROVIDER_ID, restrictions).Provider.Id, Is.EqualTo(OWN_PROVIDER_ID));
        }
    }

    /// <summary>
    /// What the provider which fills a template has to meet, for content which demands LOW.
    /// </summary>
    private ChatRestrictions RestrictionsOf(bool isPrepared)
    {
        var source = new DocumentExportSource("A chat", ChatRestrictions.NONE with { ProviderConfidence = ConfidenceLevel.LOW }, SOURCE_PROVIDER_ID);
        var analysis = new DocumentTemplateAnalysisResult(null, null, DocumentTemplateAnalysisIssue.NONE, IsPrepared: isPrepared);
        return DocumentTemplateFillingService.RestrictionsOf(source, analysis, this.settingsManager);
    }

    private static ChatRestrictions ForSelfHostedModels() => ChatRestrictions.NONE with { DataSecurity = DataSourceSecurity.SELF_HOSTED };

    private AIOperationProviderChoice Choose(string? sourceProviderId, ChatRestrictions restrictions)
    {
        var resolver = new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance);
        return resolver.Preview(DocumentTemplateFillingOperation.GetProviderSettings(this.settingsManager), restrictions.ProviderConfidence, DocumentTemplateFillingService.GetProviderOptions(sourceProviderId, restrictions, this.settingsManager));
    }

    /// <summary>
    /// Adds the model selected in the chat of the content, the one which may be picked for filling, and the app-wide default.
    /// </summary>
    /// <remarks>
    /// A self-hosted provider is marked as such, as the provider dialog does, since only that mark lets it see the
    /// data of a data source which allows self-hosted models only.
    /// </remarks>
    private void AddProviders(LLMProviders source, LLMProviders own, LLMProviders appDefault)
    {
        this.AddProvider(SOURCE_PROVIDER_ID, source);
        this.AddProvider(OWN_PROVIDER_ID, own);
        this.AddProvider(DEFAULT_PROVIDER_ID, appDefault);
        this.settingsManager.ConfigurationData.App.PreselectedProvider = DEFAULT_PROVIDER_ID;
    }

    private void AddProvider(string id, LLMProviders llmProvider)
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Add(new AIStudio.Settings.Provider((uint)providers.Count + 1, id, $"Instance {providers.Count + 1}", llmProvider, new("test-model", null), IsSelfHosted: llmProvider is LLMProviders.SELF_HOSTED));
    }
}