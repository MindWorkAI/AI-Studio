using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.Services;
using AIStudio.Tools.Web;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks the restrictions content carries out of a chat, and how another thread takes them over.
/// </summary>
/// <remarks>
/// Content which leaves a chat, such as a message sent to an assistant, must demand there what it
/// demanded in the chat: an answer written from mails must not reach a provider or a tool there which
/// the chat would have kept from it. Each part only ever tightens, wherever the content goes.<br/><br/>
///
/// The checks of a provider reach the settings through Program.SERVICE_PROVIDER, as in the app.
/// </remarks>
[TestFixture]
public sealed class ChatRestrictionsTests
{
    private const string DATA_SOURCE_ID = "3e8b1d6f-9a2c-4f7e-b5d1-6c4a9e2f8b17";
    private const string MAILBOX_ID = "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c";
    private const string CLOUD_PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    private const string SELF_HOSTED_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateSettings()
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
    public void TheStricterOfEachPartWins()
    {
        var fromDataSource = new ChatRestrictions(ConfidenceLevel.HIGH, DataSourceSecurity.ALLOW_ANY, new(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataOrigin.DATA_SOURCE, DATA_SOURCE_ID), []).WithWebAddressesWrittenByModelIn("See https://example.org/report.");
        var fromMailbox = new ChatRestrictions(ConfidenceLevel.LOW, DataSourceSecurity.SELF_HOSTED, new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, MAILBOX_ID), []).WithWebAddressesWrittenByModelIn("See https://example.org/minutes.");

        foreach (var combined in new[] { fromDataSource.StricterOf(fromMailbox), fromMailbox.StricterOf(fromDataSource) })
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(combined.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
                Assert.That(combined.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED), "Data for self-hosted providers only keeps them as the only choice, whichever side brings it.");
                Assert.That(combined.OutboundData.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
                Assert.That(combined.OutboundData.Reference, Is.EqualTo(MAILBOX_ID), "The source which demands the strictest restriction is the one to name.");
                Assert.That(combined.WebAddressesWrittenByModels, Is.EquivalentTo(new[] { RequestKey("https://example.org/report"), RequestKey("https://example.org/minutes") }), "What models wrote on either side never counts as given.");
            }
        }
    }

    [Test]
    public void TheAddressesInATextAModelWroteAreKeptAsTheServerGetsAskedForThem()
    {
        var restrictions = ChatRestrictions.NONE.WithWebAddressesWrittenByModelIn("The report is on https://EXAMPLE.org/report#summary, and the minutes are on http://10.20.30.40:8000/minutes/. Write to ftp://example.org/upload.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(restrictions.WebAddressesWrittenByModels, Is.EquivalentTo(new[] { RequestKey("https://example.org/report"), RequestKey("http://10.20.30.40:8000/minutes/") }), "Only addresses a web page could be read from count, compared as the server gets asked for them.");
            Assert.That(ChatRestrictions.NONE.WebAddressesWrittenByModels, Is.Empty, "Adding addresses leaves NONE as it is.");
        }
    }

    [Test]
    public void RestrictionsWhichDemandNothingChangeNothing()
    {
        var restrictions = new ChatRestrictions(ConfidenceLevel.MEDIUM, DataSourceSecurity.ALLOW_ANY, new(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataOrigin.DATA_SOURCE, DATA_SOURCE_ID), []).WithWebAddressesWrittenByModelIn("See https://example.org/report.");

        using (Assert.EnterMultipleScope())
        {
            AssertSame(restrictions.StricterOf(ChatRestrictions.NONE), restrictions);
            AssertSame(ChatRestrictions.NONE.StricterOf(restrictions), restrictions);
        }
    }

    /// <summary>
    /// Whoever is bound as strictly already may learn of content without being bound any further.
    /// </summary>
    [Test]
    public void EachPartDecidesWhetherRestrictionsAreStrictEnough()
    {
        var bound = new ChatRestrictions(ConfidenceLevel.MEDIUM, DataSourceSecurity.ALLOW_ANY, new(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataOrigin.DATA_SOURCE, DATA_SOURCE_ID), []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatRestrictions.NONE.IsAtLeastAsStrictAs(ChatRestrictions.NONE), Is.True);
            Assert.That(bound.IsAtLeastAsStrictAs(bound), Is.True);
            Assert.That(bound.IsAtLeastAsStrictAs(ChatRestrictions.NONE), Is.True);
            Assert.That(bound.IsAtLeastAsStrictAs(bound.WithWebAddressesWrittenByModelIn("See https://example.org/report.")), Is.True, "An address which a model wrote keeps nobody from reading the content.");
            Assert.That(ChatRestrictions.NONE.IsAtLeastAsStrictAs(bound with { DataSecurity = DataSourceSecurity.ALLOW_ANY, ProviderConfidence = ConfidenceLevel.NONE, OutboundData = OutboundDataRequirement.NONE }), Is.True, "Data for any provider demands nothing.");

            Assert.That(bound.IsAtLeastAsStrictAs(bound with { ProviderConfidence = ConfidenceLevel.HIGH }), Is.False);
            Assert.That(bound.IsAtLeastAsStrictAs(bound with { DataSecurity = DataSourceSecurity.SELF_HOSTED }), Is.False);
            Assert.That(bound.IsAtLeastAsStrictAs(bound with { OutboundData = new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, MAILBOX_ID) }), Is.False);
            Assert.That(bound.IsAtLeastAsStrictAs(bound with { OutboundData = new((OutboundDataRestriction)99, OutboundDataOrigin.MAILBOX, MAILBOX_ID) }), Is.False, "A restriction which nobody knows counts as the strictest one.");
        }
    }

    [Test]
    public void TheRestrictionsOfAChatComeAlongIntoAnother()
    {
        var sourceChat = new ChatThread();
        sourceChat.RequireProviderConfidence(ConfidenceLevel.HIGH);
        sourceChat.RequireDataSecurity(DataSourceSecurity.SELF_HOSTED);
        sourceChat.RequireOutboundDataRestriction(new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, MAILBOX_ID));
        sourceChat.RequireRestrictions(ChatRestrictions.NONE.WithWebAddressesWrittenByModelIn("See https://example.org/report."));
        var otherChat = new ChatThread();

        otherChat.RequireRestrictions(sourceChat.CaptureRestrictions());

        AssertSame(otherChat.CaptureRestrictions(), sourceChat.CaptureRestrictions());
    }

    [Test]
    public void ContentWhichDemandsLessLoosensNothing()
    {
        var chat = new ChatThread();
        chat.RequireProviderConfidence(ConfidenceLevel.HIGH);
        chat.RequireDataSecurity(DataSourceSecurity.SELF_HOSTED);
        chat.RequireOutboundDataRestriction(new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, MAILBOX_ID));
        chat.RequireRestrictions(ChatRestrictions.NONE.WithWebAddressesWrittenByModelIn("See https://example.org/report."));
        var before = chat.CaptureRestrictions();

        chat.RequireRestrictions(new(ConfidenceLevel.LOW, DataSourceSecurity.ALLOW_ANY, new(OutboundDataRestriction.UNRESTRICTED, OutboundDataOrigin.DATA_SOURCE, DATA_SOURCE_ID), []));
        chat.RequireRestrictions(ChatRestrictions.NONE);

        AssertSame(chat.CaptureRestrictions(), before);
    }

    [Test]
    public void TighteningACopyOfAChatLeavesTheChatAsItIs()
    {
        // An assistant starts a chat from a copy of its own thread:
        var assistantThread = new ChatThread();
        var chatToStart = assistantThread with { };

        chatToStart.RequireRestrictions(new(ConfidenceLevel.HIGH, DataSourceSecurity.SELF_HOSTED, new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, MAILBOX_ID), []));

        using (Assert.EnterMultipleScope())
        {
            AssertSame(chatToStart.CaptureRestrictions(), new(ConfidenceLevel.HIGH, DataSourceSecurity.SELF_HOSTED, new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, MAILBOX_ID), []));
            AssertSame(assistantThread.CaptureRestrictions(), ChatRestrictions.NONE);
        }
    }

    [Test]
    public void ASnapshotKeepsWhatTheChatDemandedWhenItWasTaken()
    {
        var chat = new ChatThread();
        chat.RequireProviderConfidence(ConfidenceLevel.LOW);
        var snapshot = chat.CaptureRestrictions();

        chat.RequireProviderConfidence(ConfidenceLevel.HIGH);
        chat.RequireDataSecurity(DataSourceSecurity.SELF_HOSTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot.ProviderConfidence, Is.EqualTo(ConfidenceLevel.LOW), "Content which left the chat does not hold what the chat read afterward.");
            Assert.That(snapshot.DataSecurity, Is.EqualTo(DataSourceSecurity.NOT_SPECIFIED));
        }
    }

    [Test]
    public void OnlyASelfHostedProviderMaySeeContentForSelfHostedProvidersOnly()
    {
        var cloudProvider = this.AddProvider(CLOUD_PROVIDER_ID, LLMProviders.OPEN_AI, isSelfHosted: false);
        var selfHostedProvider = this.AddProvider(SELF_HOSTED_PROVIDER_ID, LLMProviders.SELF_HOSTED, isSelfHosted: true);
        var restrictions = ChatRestrictions.NONE with { DataSecurity = DataSourceSecurity.SELF_HOSTED };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(restrictions.IsLLMProviderAllowed(cloudProvider), Is.False);
            Assert.That(restrictions.IsLLMProviderAllowed(selfHostedProvider), Is.True);
            Assert.That(ChatRestrictions.NONE.IsLLMProviderAllowed(cloudProvider), Is.True, "Content which demands nothing may go to any provider.");
        }
    }

    [Test]
    public void AProviderBelowTheDemandedConfidenceMayNotSeeTheContent()
    {
        var provider = this.AddProvider(CLOUD_PROVIDER_ID, LLMProviders.OPEN_AI, isSelfHosted: false);
        var level = provider.GetConfidenceLevel(this.settingsManager);
        var higherLevels = Enum.GetValues<ConfidenceLevel>().Where(candidate => candidate > level).ToList();
        Assume.That(higherLevels, Is.Not.Empty, "The provider has the highest level there is, so no content can demand more of it.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((ChatRestrictions.NONE with { ProviderConfidence = level }).IsLLMProviderAllowed(provider), Is.True);
            Assert.That((ChatRestrictions.NONE with { ProviderConfidence = higherLevels.Min() }).IsLLMProviderAllowed(provider), Is.False);
        }
    }

    /// <remarks>
    /// Each kind of provider the check does not know counts as one without any confidence, which would keep every
    /// recording from being transcribed as soon as a chat demands something.
    /// </remarks>
    [Test]
    public void ATranscriptionProviderHasToMeetTheSameDemands()
    {
        var cloudProvider = this.AddTranscriptionProvider(CLOUD_PROVIDER_ID, LLMProviders.OPEN_AI, isSelfHosted: false);
        var selfHostedProvider = this.AddTranscriptionProvider(SELF_HOSTED_PROVIDER_ID, LLMProviders.SELF_HOSTED, isSelfHosted: true);
        var onlySelfHosted = ChatRestrictions.NONE with { DataSecurity = DataSourceSecurity.SELF_HOSTED };
        this.settingsManager.ConfigurationData.Confidence.ConfidenceScheme = ConfidenceSchemes.CUSTOM;
        this.settingsManager.ConfigurationData.Confidence.CustomConfidenceScheme[LLMProviders.OPEN_AI] = ConfidenceLevel.MEDIUM;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatRestrictions.NONE.IsLLMProviderAllowed(cloudProvider), Is.True);
            Assert.That((ChatRestrictions.NONE with { ProviderConfidence = ConfidenceLevel.MEDIUM }).IsLLMProviderAllowed(cloudProvider), Is.True);
            Assert.That((ChatRestrictions.NONE with { ProviderConfidence = ConfidenceLevel.HIGH }).IsLLMProviderAllowed(cloudProvider), Is.False);
            Assert.That(onlySelfHosted.IsLLMProviderAllowed(cloudProvider), Is.False);
            Assert.That(onlySelfHosted.IsLLMProviderAllowed(selfHostedProvider), Is.True);
        }

        this.settingsManager.ConfigurationData.App.ProhibitedProviders.Add(LLMProviders.OPEN_AI);

        Assert.That(ChatRestrictions.NONE.IsLLMProviderAllowed(cloudProvider), Is.False, "A prohibited provider hears nothing, whatever the chat demands.");
    }

    [Test]
    public void OnlyATranscriptionProviderWhichMeetsTheDemandsHearsARecordingOfAChat()
    {
        var provider = this.AddTranscriptionProvider(CLOUD_PROVIDER_ID, LLMProviders.OPEN_AI, isSelfHosted: false);
        this.settingsManager.ConfigurationData.Confidence.ConfidenceScheme = ConfidenceSchemes.CUSTOM;
        this.settingsManager.ConfigurationData.Confidence.CustomConfidenceScheme[LLMProviders.OPEN_AI] = ConfidenceLevel.MEDIUM;

        // Finding the provider reads only the settings, so the other services stay out of this test:
        using var transcriptionService = new MediaTranscriptionService(null!, this.settingsManager, null!, [], NullLogger<MediaTranscriptionService>.Instance);
        var nobodyChoseIt = transcriptionService.GetUsableProvider(ChatRestrictions.NONE);
        this.settingsManager.ConfigurationData.App.UseTranscriptionProvider = provider.Id;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(nobodyChoseIt, Is.Null);
            Assert.That(transcriptionService.GetUsableProvider(ChatRestrictions.NONE with { ProviderConfidence = ConfidenceLevel.MEDIUM }), Is.EqualTo(provider));
            Assert.That(transcriptionService.GetUsableProvider(ChatRestrictions.NONE with { ProviderConfidence = ConfidenceLevel.HIGH }), Is.Null);
        }
    }

    [Test]
    public void AChatAndItsRestrictionsAllowTheSameProviders()
    {
        var cloudProvider = this.AddProvider(CLOUD_PROVIDER_ID, LLMProviders.OPEN_AI, isSelfHosted: false);
        var selfHostedProvider = this.AddProvider(SELF_HOSTED_PROVIDER_ID, LLMProviders.SELF_HOSTED, isSelfHosted: true);
        var chat = new ChatThread();
        chat.RequireDataSecurity(DataSourceSecurity.SELF_HOSTED);
        ChatThread? newChat = null;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.IsLLMProviderAllowed(cloudProvider), Is.EqualTo(chat.CaptureRestrictions().IsLLMProviderAllowed(cloudProvider)));
            Assert.That(chat.IsLLMProviderAllowed(selfHostedProvider), Is.EqualTo(chat.CaptureRestrictions().IsLLMProviderAllowed(selfHostedProvider)));
            Assert.That(newChat.IsLLMProviderAllowed(cloudProvider), Is.True, "A new chat demands nothing yet.");
        }
    }

    private static void AssertSame(ChatRestrictions actual, ChatRestrictions expected)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(actual.ProviderConfidence, Is.EqualTo(expected.ProviderConfidence));
            Assert.That(actual.DataSecurity, Is.EqualTo(expected.DataSecurity));
            Assert.That(actual.OutboundData, Is.EqualTo(expected.OutboundData));
            Assert.That(actual.WebAddressesWrittenByModels, Is.EquivalentTo(expected.WebAddressesWrittenByModels));
        }
    }

    private static string RequestKey(string address) => WebAddresses.CreateRequestKey(new Uri(address));

    private AIStudio.Settings.Provider AddProvider(string id, LLMProviders llmProvider, bool isSelfHosted)
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Add(new((uint)providers.Count + 1, id, $"Instance {providers.Count + 1}", llmProvider, new("test-model", null), isSelfHosted));
        return this.settingsManager.GetProviderById(id);
    }

    private TranscriptionProvider AddTranscriptionProvider(string id, LLMProviders llmProvider, bool isSelfHosted)
    {
        var provider = new TranscriptionProvider { Id = id, UsedLLMProvider = llmProvider, IsSelfHosted = isSelfHosted };
        this.settingsManager.ConfigurationData.TranscriptionProviders.Add(provider);
        return provider;
    }
}
