using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ImageDescriptions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which model describes an image for a chat.
/// </summary>
/// <remarks>
/// A model picked for the descriptions describes when it may; otherwise the model of the chat, then the app-wide default.
/// Each of them has to accept images, to reach the minimum confidence of the AI task, and to satisfy what the chat
/// demands. Every test configures three providers, since a single one is the app-wide default whatever the settings name.
/// The restrictions of a chat ask the application's service provider for the settings, so these tests replace it while
/// they run and must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ImageDescriptionProviderTests
{
    private const string CHAT_PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    private const string OWN_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";
    private const string DEFAULT_PROVIDER_ID = "33333333-3333-3333-3333-333333333333";

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateSettings()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.settingsManager.ConfigurationData.App.PreselectedProvider = DEFAULT_PROVIDER_ID;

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
    public void WithoutAModelOfItsOwnTheModelOfTheChatDescribes()
    {
        this.AddProviders();

        Assert.That(this.Choose(CHAT_PROVIDER_ID).Provider.Id, Is.EqualTo(CHAT_PROVIDER_ID));
    }

    [Test]
    public void AModelPickedForTheDescriptionsDescribes()
    {
        this.AddProviders();
        this.settingsManager.ConfigurationData.ImageDescription.PreselectedProvider = OWN_PROVIDER_ID;

        Assert.That(this.Choose(CHAT_PROVIDER_ID).Provider.Id, Is.EqualTo(OWN_PROVIDER_ID));
    }

    [Test]
    public void AChatWhoseModelReadsTextOnlyGetsTheAppDefault()
    {
        this.AddProviders(chatReadsImages: false);

        Assert.That(this.Choose(CHAT_PROVIDER_ID).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
    }

    [Test]
    public void APickedModelWhichReadsTextOnlyIsPassedOver()
    {
        this.AddProviders(ownReadsImages: false);
        this.settingsManager.ConfigurationData.ImageDescription.PreselectedProvider = OWN_PROVIDER_ID;

        var choice = this.Choose(CHAT_PROVIDER_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(CHAT_PROVIDER_ID));
            Assert.That(choice.PreferredIssue, Is.EqualTo(AIOperationProviderIssue.IMAGES_NOT_SUPPORTED));
        }
    }

    [Test]
    public void WithoutAnyModelWhichReadsImagesNobodyDescribes()
    {
        this.AddProviders(chatReadsImages: false, ownReadsImages: false, defaultReadsImages: false);

        var choice = this.Choose(CHAT_PROVIDER_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.HasProvider, Is.False);
            Assert.That(choice.FallbackIssue, Is.EqualTo(AIOperationProviderIssue.IMAGES_NOT_SUPPORTED));
        }
    }

    /// <summary>
    /// Checks that the minimum confidence of the AI task rules out the fallbacks as well.
    /// </summary>
    /// <remarks>
    /// Under TRUST_ALL, a cloud provider reaches MEDIUM and a self-hosted one HIGH, so a minimum of HIGH leaves only the
    /// self-hosted default.
    /// </remarks>
    [Test]
    public void TheMinimumOfTheAITaskRulesOutTheFallbacksToo()
    {
        this.AddProviders();
        this.settingsManager.ConfigurationData.ImageDescription.MinimumProviderConfidence = ConfidenceLevel.HIGH;

        Assert.That(this.Choose(CHAT_PROVIDER_ID).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
    }

    [Test]
    public void AModelWhichMustNotSeeTheChatNeverDescribes()
    {
        this.AddProviders();
        this.settingsManager.ConfigurationData.ImageDescription.PreselectedProvider = OWN_PROVIDER_ID;

        var choice = this.Choose(CHAT_PROVIDER_ID, ChatRestrictions.NONE with { ProviderConfidence = ConfidenceLevel.HIGH });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID), "The question comes from the chat, so whoever answers it has to reach what the chat demands.");
            Assert.That(choice.PreferredIssue, Is.Not.EqualTo(AIOperationProviderIssue.NONE));
        }
    }

    [Test]
    public void AChatWithDataForSelfHostedModelsOnlyGetsOne()
    {
        this.AddProviders();

        Assert.That(this.Choose(CHAT_PROVIDER_ID, ChatRestrictions.NONE with { DataSecurity = DataSourceSecurity.SELF_HOSTED }).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
    }

    private AIOperationProviderChoice Choose(string? chatProviderId, ChatRestrictions? restrictions = null)
    {
        var demanded = restrictions ?? ChatRestrictions.NONE;
        var resolver = new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance);
        return resolver.Preview(ImageDescriptionOperation.GetProviderSettings(this.settingsManager), demanded.ProviderConfidence, ImageDescriptionService.GetProviderOptions(chatProviderId, demanded, this.settingsManager));
    }

    private void AddProviders(bool chatReadsImages = true, bool ownReadsImages = true, bool defaultReadsImages = true)
    {
        this.AddProvider(CHAT_PROVIDER_ID, LLMProviders.OPEN_AI, chatReadsImages);
        this.AddProvider(OWN_PROVIDER_ID, LLMProviders.MISTRAL, ownReadsImages);
        this.AddProvider(DEFAULT_PROVIDER_ID, LLMProviders.SELF_HOSTED, defaultReadsImages);
    }

    private void AddProvider(string id, LLMProviders llmProvider, bool readsImages)
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Add(new AIStudio.Settings.Provider((uint)providers.Count + 1, id, $"Instance {providers.Count + 1}", llmProvider, new("test-model", null), IsSelfHosted: llmProvider is LLMProviders.SELF_HOSTED)
        {
            CapabilityOverrides = new() { MultipleImageInput = readsImages },
        });
    }
}