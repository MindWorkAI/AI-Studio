using AIStudio.AIOperations;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.DocumentTemplateFilling;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which model fills a Word template with the content of an export.
/// </summary>
/// <remarks>
/// A model picked for filling fills when it may; otherwise the model which wrote the content, then the app-wide
/// default. The minimum confidence of filling applies to all of them, and so does what the content demands, e.g., the
/// data security of a data source of the chat which wrote it. Whether a model may see the content is decided through
/// Program.SERVICE_PROVIDER, as in the app, see ChatRestrictionsExtensions.IsLLMProviderAllowed. Every test
/// configures at least two providers, since a single one is the app-wide default whatever the settings name.
/// </remarks>
[TestFixture]
public sealed class DocumentTemplateFillingProviderTests
{
    private const string AUTHOR_PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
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
    public void WithoutAModelOfItsOwnTheModelWhichWroteTheContentFills()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);

        var choice = this.Choose(AUTHOR_PROVIDER_ID, ChatRestrictions.NONE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(AUTHOR_PROVIDER_ID));
            Assert.That(choice.PreferredIssue, Is.EqualTo(AIOperationProviderIssue.NOT_SET));
        }
    }

    [Test]
    public void AModelPickedForFillingFills()
    {
        this.AddProviders(LLMProviders.OPEN_AI, LLMProviders.MISTRAL, LLMProviders.SELF_HOSTED);
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.PreselectedProvider = OWN_PROVIDER_ID;

        var choice = this.Choose(AUTHOR_PROVIDER_ID, ChatRestrictions.NONE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(OWN_PROVIDER_ID));
            Assert.That(choice.UsesFallback, Is.False);
        }
    }

    [Test]
    public void WithoutAModelWhichWroteTheContentTheAppDefaultFills()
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

        Assert.That(this.Choose(AUTHOR_PROVIDER_ID, ChatRestrictions.NONE).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID), "The model which wrote the content stays below the minimum, so the self-hosted default fills.");
    }

    [Test]
    public void ContentForSelfHostedModelsKeepsAPickedCloudModelOut()
    {
        this.AddProviders(LLMProviders.SELF_HOSTED, LLMProviders.OPEN_AI, LLMProviders.MISTRAL);
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.PreselectedProvider = OWN_PROVIDER_ID;

        var choice = this.Choose(AUTHOR_PROVIDER_ID, ForSelfHostedModels());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(AUTHOR_PROVIDER_ID), "The self-hosted model which wrote the content fills instead.");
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

    private static ChatRestrictions ForSelfHostedModels() => ChatRestrictions.NONE with { DataSecurity = DataSourceSecurity.SELF_HOSTED };

    private AIOperationProviderChoice Choose(string? authorProviderId, ChatRestrictions restrictions)
    {
        var resolver = new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance);
        return resolver.Preview(DocumentTemplateFillingOperation.GetProviderSettings(this.settingsManager), restrictions.ProviderConfidence, DocumentTemplateFillingService.GetProviderOptions(authorProviderId, restrictions, this.settingsManager));
    }

    /// <summary>
    /// Adds the model which wrote the content, the one which may be picked for filling, and the app-wide default.
    /// </summary>
    /// <remarks>
    /// A self-hosted provider is marked as such, as the provider dialog does, since only that mark lets it see the
    /// data of a data source which allows self-hosted models only.
    /// </remarks>
    private void AddProviders(LLMProviders author, LLMProviders own, LLMProviders appDefault)
    {
        this.AddProvider(AUTHOR_PROVIDER_ID, author);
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