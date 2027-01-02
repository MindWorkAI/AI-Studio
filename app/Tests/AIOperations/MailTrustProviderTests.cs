using AIStudio.AIOperations;
using AIStudio.AIOperations.MailTrust;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail.Trust;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which model rates a mail, and thus receives it.
/// </summary>
/// <remarks>
/// A model picked for the check rates when it may; otherwise the model of the chat, then the app-wide default. Each of them has to
/// reach the minimum of the AI task and the level of the mailbox. Every test configures at least two providers, since a single
/// one is the app-wide default whatever the settings name. Under TRUST_ALL, a cloud provider reaches MEDIUM and a self-hosted
/// one HIGH.
/// </remarks>
[TestFixture]
public sealed class MailTrustProviderTests
{
    private const string CHAT_PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    private const string OWN_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";
    private const string DEFAULT_PROVIDER_ID = "33333333-3333-3333-3333-333333333333";

    private SettingsManager settingsManager = null!;

    [SetUp]
    public void CreateSettings()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.AddProvider(CHAT_PROVIDER_ID, LLMProviders.OPEN_AI);
        this.AddProvider(OWN_PROVIDER_ID, LLMProviders.MISTRAL);
        this.AddProvider(DEFAULT_PROVIDER_ID, LLMProviders.SELF_HOSTED);
        this.settingsManager.ConfigurationData.App.PreselectedProvider = DEFAULT_PROVIDER_ID;
    }

    [Test]
    public void TheModelsRateInTheirOrder()
    {
        Assert.That(this.Choose(null).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
        Assert.That(this.Choose(CHAT_PROVIDER_ID).Provider.Id, Is.EqualTo(CHAT_PROVIDER_ID));

        this.settingsManager.ConfigurationData.MailTrust.PreselectedProvider = OWN_PROVIDER_ID;
        Assert.That(this.Choose(CHAT_PROVIDER_ID).Provider.Id, Is.EqualTo(OWN_PROVIDER_ID));
    }

    [Test]
    public void TheLevelOfTheMailboxRulesOutEveryModelBelow()
    {
        this.settingsManager.ConfigurationData.MailTrust.PreselectedProvider = OWN_PROVIDER_ID;
        var choice = this.Choose(CHAT_PROVIDER_ID, ConfidenceLevel.HIGH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
            Assert.That(choice.PreferredIssue, Is.EqualTo(AIOperationProviderIssue.NOT_ALLOWED_FOR_CONTENT));
        }
    }

    [Test]
    public void AMailboxWithoutALevelIsClosedToEveryModel()
    {
        Assert.That(this.Choose(CHAT_PROVIDER_ID, ConfidenceLevel.NONE).HasProvider, Is.False);
    }

    [Test]
    public void TheMinimumOfTheCheckRulesOutTheFallbacksToo()
    {
        this.settingsManager.ConfigurationData.MailTrust.MinimumProviderConfidence = ConfidenceLevel.HIGH;

        Assert.That(this.Choose(CHAT_PROVIDER_ID).Provider.Id, Is.EqualTo(DEFAULT_PROVIDER_ID));
    }

    private AIOperationProviderChoice Choose(string? chatProviderId, ConfidenceLevel mailboxLevel = ConfidenceLevel.MEDIUM)
    {
        var mailbox = new DataSourceMailbox { ConfidenceLevel = mailboxLevel };
        var resolver = new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance);
        return resolver.Preview(MailTrustOperation.GetProviderSettings(this.settingsManager), mailbox.ConfidenceLevel, MailTrustService.GetProviderOptions(chatProviderId, mailbox, this.settingsManager));
    }

    private void AddProvider(string id, LLMProviders llmProvider)
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Add(new AIStudio.Settings.Provider((uint)providers.Count + 1, id, $"Instance {providers.Count + 1}", llmProvider, new("test-model", null), IsSelfHosted: llmProvider is LLMProviders.SELF_HOSTED));
    }
}