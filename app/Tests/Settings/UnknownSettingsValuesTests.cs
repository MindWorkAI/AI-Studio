using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using AIStudio.Agents.Sessions;
using AIStudio.AIOperations.PluginAudit;
using AIStudio.Assistants.Agenda;
using AIStudio.Assistants.BatchProcessing;
using AIStudio.Assistants.Coding;
using AIStudio.Assistants.ERI;
using AIStudio.Assistants.IconFinder;
using AIStudio.Assistants.RewriteImprove;
using AIStudio.Assistants.SlideBuilder;
using AIStudio.Assistants.TextSummarizer;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Provider.HuggingFace;
using AIStudio.Provider.SelfHosted;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Serialization;
using AIStudio.Tools;
using AIStudio.Tools.ERIClient.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.Assistants;
using AIStudio.Tools.PowerPoint;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem;

using ContentType = AIStudio.Chat.ContentType;
using EMailWritingStyles = AIStudio.Assistants.EMail.WritingStyles;
using ERIContentType = AIStudio.Tools.ERIClient.DataModel.ContentType;
using OperatingSystem = AIStudio.Assistants.ERI.OperatingSystem;
using RewriteImproveWritingStyles = AIStudio.Assistants.RewriteImprove.WritingStyles;
using Version = AIStudio.Settings.Version;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks that a name which only a newer version of AI Studio knows never loosens the protection of the settings.
/// </summary>
/// <remarks>
/// Whoever adds an enumeration to the settings gets a red test here until UnknownSettingsValues says what an unknown
/// name counts as, or until the list below says that the enumeration protects nothing.
/// </remarks>
[TestFixture]
public sealed class UnknownSettingsValuesTests
{
    private const string UNKNOWN_NAME = "FROM_A_NEWER_VERSION";

    /// <summary>
    /// The enumerations of the settings which protect no data, so that an unknown name may count as the member with
    /// the underlying value 0.
    /// </summary>
    private static readonly HashSet<Type> PROTECT_NOTHING =
    [
        // The app, its window, its updates, and its previews. Without a policy, no temporary chat gets deleted:
        typeof(AddressForm),
        typeof(ConfigurableAssistant),
        typeof(InterfaceSize),
        typeof(LangBehavior),
        typeof(NavBehavior),
        typeof(PluginCategory),
        typeof(PreviewFeatures),
        typeof(PreviewVisibility),
        typeof(StartPage),
        typeof(Themes),
        typeof(UpdateInstallation),
        typeof(Version),
        typeof(WorkspaceDisplayBehavior),
        typeof(WorkspaceStorageBehavior),
        typeof(WorkspaceStorageTemporaryMaintenancePolicy),

        // The providers. Nobody can select one whose family is unknown:
        typeof(HFInferenceProvider),
        typeof(Host),
        typeof(LLMProviders),
        typeof(TranscriptionOpusBitrate),

        // The last tests of the databases a tool asks. An unknown outcome is none, so it never counts as a passed test:
        typeof(ToolBackendCheckOutcome),
        typeof(ToolBackendPart),

        // The data sources. With an unknown way to sign in, AI Studio sends neither a password nor a token:
        typeof(AuthMethod),
        typeof(DataSourceERIUsernamePasswordMode),
        typeof(DataSourceRetrievalMode),
        typeof(DataSourceType),
        typeof(ERIVersion),
        typeof(MailboxMaxAge),

        // The chat, and the assistants in general:
        typeof(AddChatProviderBehavior),
        typeof(AssistantInputsWhenLeaving),
        typeof(AssistantOfferBehavior),
        typeof(AssistantStartMode),
        typeof(ChatPageReturnBehavior),
        typeof(CommonLanguages),
        typeof(ContextWindowFullBehavior),
        typeof(FileExportFormat),
        typeof(LoadingChatProviderBehavior),
        typeof(SendBehavior),
        typeof(SendToChatDataSourceBehavior),
        typeof(UnfilledFieldsBehavior),

        // The agent team. With an unknown level, a team gets the smallest budget:
        typeof(AgentBudgetLevel),

        // The choices of single assistants. The ERI assistant only writes them into the specification of a server:
        typeof(AllowedLLMProviders),
        typeof(AudienceAgeGroup),
        typeof(AudienceExpertise),
        typeof(AudienceOrganizationalLevel),
        typeof(AudienceProfile),
        typeof(Auth),
        typeof(BatchProcessingCsvSeparator),
        typeof(BatchProcessingOutputMode),
        typeof(BatchProcessingPromptSource),
        typeof(CommonCodingLanguages),
        typeof(Complexity),
        typeof(DataSources),
        typeof(EMailWritingStyles),
        typeof(IconSources),
        typeof(LayoutPurpose),
        typeof(NumberParticipants),
        typeof(OperatingSystem),
        typeof(PresentationOccasion),
        typeof(ProgrammingLanguages),
        typeof(RewriteImproveWritingStyles),
        typeof(SentenceStructure),
        typeof(TemplateSlideUse),

        // The messages of a chat template, which show what happened, but decide nothing:
        typeof(BibliographicReferenceType),
        typeof(ChatRole),
        typeof(ContentType),
        typeof(EarlyAnswerEndReason),
        typeof(ERIContentType),
        typeof(PaperForm),
        typeof(PromptInjectionFindingCategory),
        typeof(PromptInjectionSourceKind),
        typeof(RetrievalContentCategory),
        typeof(RetrievalContentType),
        typeof(SourceOrigin),
        typeof(ToolApprovalDecision),
        typeof(ToolInvocationTraceStatus),
    ];

    private static IEnumerable<Type> TypesOfTheSettings() => JsonTestRoots.Stored()
        .Select(testCase => (JsonTestRoot)testCase.Arguments[0]!)
        .Where(root => ReferenceEquals(root.Options, SettingsManager.JSON_OPTIONS))
        .SelectMany(root => JsonTypeGraph.Collect(root.Type, root.Options))
        .Distinct();

    private static IEnumerable<Type> EnumerationsOfTheSettings() => TypesOfTheSettings()
        .Select(type => Nullable.GetUnderlyingType(type) ?? type)
        .Where(type => type.IsEnum)
        .Distinct()
        .OrderBy(type => type.FullName, StringComparer.Ordinal);

    private static IEnumerable<TestCaseData> ConfidenceLevelsOfTheSettings() =>
        from type in TypesOfTheSettings()
        let typeInfo = SettingsManager.JSON_OPTIONS.GetTypeInfo(type)
        where typeInfo.Kind is JsonTypeInfoKind.Object
        from property in typeInfo.Properties
        where property.PropertyType == typeof(ConfidenceLevel) && !JsonContractDescription.IsIgnored(property)
        select new TestCaseData(type, property.Name).SetArgDisplayNames(JsonContractDescription.TypeName(type), property.Name);

    [Test]
    public void EveryEnumerationOfTheSettingsHasADecisionAboutUnknownNames()
    {
        var undecided = EnumerationsOfTheSettings().Where(enumeration => !UnknownSettingsValues.TryGet(enumeration, out _) && !PROTECT_NOTHING.Contains(enumeration)).Select(enumeration => enumeration.FullName);
        var outdated = PROTECT_NOTHING.Where(enumeration => UnknownSettingsValues.TryGet(enumeration, out _) || !EnumerationsOfTheSettings().Contains(enumeration)).Select(enumeration => enumeration.FullName);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(undecided, Is.Empty, "When it protects data of the user, add it to UnknownSettingsValues with its strictest value. Otherwise, add it to the list of this test.");
            Assert.That(outdated, Is.Empty, "The list of this test names enumerations which UnknownSettingsValues knows or which the settings no longer have.");
        }
    }

    [Test]
    public void AnUnknownNameNeverLoosensTheProtection()
    {
        using (Assert.EnterMultipleScope())
        {
            AssertCountsAsStrictest(ConfidenceLevel.HIGH, ConfidenceLevel.MEDIUM, ConfidenceLevel.MODERATE, ConfidenceLevel.LOW, ConfidenceLevel.VERY_LOW, ConfidenceLevel.UNKNOWN, ConfidenceLevel.UNTRUSTED, ConfidenceLevel.NONE);
            AssertCountsAsStrictest(ConfidenceSchemes.LOCAL_TRUST_ONLY, ConfidenceSchemes.TRUST_ALL, ConfidenceSchemes.TRUST_USA_EUROPE, ConfidenceSchemes.TRUST_USA, ConfidenceSchemes.TRUST_EUROPE, ConfidenceSchemes.TRUST_ASIA, ConfidenceSchemes.CUSTOM);
            AssertCountsAsStrictest(DataSourceSecurity.NOT_SPECIFIED, DataSourceSecurity.ALLOW_ANY, DataSourceSecurity.SELF_HOSTED);
            AssertCountsAsStrictest(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataRestriction.UNRESTRICTED);
            AssertCountsAsStrictest(ToolApprovalMode.ASK_FOR_EVERY_TOOL, ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL, ToolApprovalMode.NEVER_ASK);
            AssertCountsAsStrictest(ImageInputMode.DISABLED, ImageInputMode.DESCRIBE, ImageInputMode.NATIVE);
            AssertCountsAsStrictest(PluginAuditLevel.SAFE, PluginAuditLevel.CAUTION, PluginAuditLevel.DANGEROUS, PluginAuditLevel.UNKNOWN);
            AssertCountsAsStrictest(EnterpriseEncryptionFormat.V2, EnterpriseEncryptionFormat.V1);
            AssertCountsAsStrictest(MailboxTransportSecurity.UNKNOWN, MailboxTransportSecurity.SSL_ON_CONNECT, MailboxTransportSecurity.STARTTLS);
            AssertCountsAsStrictest(MailboxAuthMethod.UNKNOWN, MailboxAuthMethod.PASSWORD);
            AssertCountsAsStrictest(FileAttachmentType.FORBIDDEN, FileAttachmentType.DOCUMENT, FileAttachmentType.IMAGE, FileAttachmentType.AUDIO);
            AssertCountsAsStrictest(ContentImageSource.LOCAL_PATH, ContentImageSource.BASE64, ContentImageSource.URL);
        }
    }

    [TestCaseSource(nameof(ConfidenceLevelsOfTheSettings))]
    public void AnUnknownConfidenceLevelIsTheHighestMinimum(Type type, string property)
    {
        var typeInfo = SettingsManager.JSON_OPTIONS.GetTypeInfo(type);
        var data = Deserialize($$"""{ "{{property}}": "{{UNKNOWN_NAME}}" }""", type);
        var level = typeInfo.Properties.Single(candidate => candidate.Name == property).Get!(data);

        // A mailbox with the level NONE is closed to every provider, while HIGH would open it to some:
        var expected = type == typeof(DataSourceMailbox) ? ConfidenceLevel.NONE : ConfidenceLevel.HIGH;
        Assert.That(level, Is.EqualTo(expected), "When the level is no minimum which a provider has to reach, the property needs a converter of its own, see MailboxConfidenceLevelConverter.");
    }

    [Test]
    public void AnUnknownResultOfASecurityAuditLetsNoPluginPass()
    {
        var audit = Deserialize<PluginAssistantAudit>($$"""{ "Level": "{{UNKNOWN_NAME}}" }""");

        Assert.That(audit.Level, Is.EqualTo(PluginAuditLevel.UNKNOWN));
    }

    [Test]
    public void AnUnknownOutcomeOfATestIsNoPassedTest()
    {
        var tools = Deserialize<DataTools>($$"""{ "ScholarlyBackendTests": { "scientific_literature.arxiv": { "TestedAtUtc": "2026-12-31T13:05:00+00:00", "Checks": [ { "Part": "{{UNKNOWN_NAME}}", "Server": "arxiv.org", "Outcome": "{{UNKNOWN_NAME}}" } ] } } }""");

        Assert.That(tools.ScholarlyBackendTests["scientific_literature.arxiv"].Checks, Is.EqualTo(new ToolBackendCheck[] { new() { Part = ToolBackendPart.UNKNOWN, Server = "arxiv.org", Outcome = ToolBackendCheckOutcome.UNKNOWN } }));
    }

    /// <summary>
    /// A provider of a newer version, and one whose level only a newer version knows.
    /// </summary>
    [Test]
    public void AnUnknownLevelOfAProviderIsNoTrust()
    {
        const string SCHEME = $$"""
                                {
                                  "OPEN_AI": "{{UNKNOWN_NAME}}",
                                  "{{UNKNOWN_NAME}}": "HIGH",
                                  "ANOTHER_{{UNKNOWN_NAME}}": { "Level": [ "HIGH" ] },
                                  "MISTRAL": "MEDIUM"
                                }
                                """;

        var expected = new Dictionary<LLMProviders, ConfidenceLevel>
        {
            [LLMProviders.OPEN_AI] = ConfidenceLevel.UNTRUSTED,
            [LLMProviders.MISTRAL] = ConfidenceLevel.MEDIUM,
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Deserialize<DataConfidence>($$"""{ "CustomConfidenceScheme": {{SCHEME}} }""").CustomConfidenceScheme, Is.EquivalentTo(expected));
            Assert.That(Deserialize<Dictionary<LLMProviders, ConfidenceLevel>>(SCHEME), Is.EquivalentTo(expected), "The value from before a configuration plugin took over is stored on its own.");
        }
    }

    [Test]
    public void AnUnknownUpdateIntervalStillLooksForUpdates() => Assert.That(Deserialize<UpdateInterval>($"\"{UNKNOWN_NAME}\""), Is.EqualTo(UpdateInterval.ONCE_STARTUP), "Whoever went back to an older version waits for the one which fixes the bug.");

    [TestCaseSource(nameof(EnumerationsOfTheSettings))]
    public void KnownValuesAreWrittenAndReadAsEver(Type enumeration)
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var value in Enum.GetValues(enumeration))
            {
                var json = JsonSerializer.Serialize(value, enumeration, SettingsManager.JSON_OPTIONS);
                Assert.That(json, Is.EqualTo($"\"{value}\""));
                Assert.That(Deserialize(json, enumeration), Is.EqualTo(value));
            }
        }
    }

    [Test]
    public void KnownValuesWithAConverterOfTheirOwnAreWrittenAndReadAsEver()
    {
        var scheme = Enum.GetValues<LLMProviders>().ToDictionary(provider => provider, provider => Enum.GetValues<ConfidenceLevel>()[(int)provider % Enum.GetValues<ConfidenceLevel>().Length]);
        var json = JsonSerializer.Serialize(scheme, SettingsManager.JSON_OPTIONS);
        var texts = scheme.ToDictionary(entry => entry.Key.ToString(), entry => entry.Value.ToString());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json, Is.EqualTo(JsonSerializer.Serialize(texts, SettingsManager.JSON_OPTIONS)));
            Assert.That(Deserialize<Dictionary<LLMProviders, ConfidenceLevel>>(json), Is.EquivalentTo(scheme));

            foreach (var level in Enum.GetValues<ConfidenceLevel>())
                Assert.That(Deserialize<DataSourceMailbox>($$"""{ "ConfidenceLevel": "{{level}}" }""").ConfidenceLevel, Is.EqualTo(level));

            foreach (var level in Enum.GetValues<PluginAuditLevel>())
                Assert.That(Deserialize<PluginAssistantAudit>($$"""{ "Level": "{{level}}" }""").Level, Is.EqualTo(level));
        }
    }

    /// <summary>
    /// Such settings are damaged, so AI Studio must not go on with a value which nobody chose, and store it.
    /// </summary>
    [TestCase("4711")]
    [TestCase("true")]
    [TestCase("null")]
    [TestCase("""{ "Name": "HIGH" }""")]
    [TestCase("""[ "HIGH" ]""")]
    public void AnythingButATextKeepsTheSettingsFromBeingRead(string value)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => Deserialize<DataConfidence>($$"""{ "GlobalMinimumConfidence": {{value}} }"""), Throws.InstanceOf<JsonException>());
            Assert.That(() => Deserialize<DataConfidence>($$"""{ "CustomConfidenceScheme": { "OPEN_AI": {{value}} } }"""), Throws.InstanceOf<JsonException>());
            Assert.That(() => Deserialize<DataSourceMailbox>($$"""{ "ConfidenceLevel": {{value}} }"""), Throws.InstanceOf<JsonException>());
            Assert.That(() => Deserialize<PluginAssistantAudit>($$"""{ "Level": {{value}} }"""), Throws.InstanceOf<JsonException>());
        }
    }

    private static void AssertCountsAsStrictest<TEnum>(TEnum strictest, params TEnum[] otherValues) where TEnum : struct, Enum
    {
        Assert.That(Deserialize<TEnum>($"\"{UNKNOWN_NAME}\""), Is.EqualTo(strictest));
        Assert.That(Enum.GetValues<TEnum>(), Is.EquivalentTo(otherValues.Append(strictest)), $"{typeof(TEnum).Name} changed. Versions of AI Studio which are already out there take a new value for {strictest}, so nothing may be added which is stricter than that. When the new value is less strict, add it here.");
    }

    private static T Deserialize<T>(string json) => (T)Deserialize(json, typeof(T));

    private static object Deserialize(string json, Type type) => JsonSerializer.Deserialize(json, type, SettingsManager.JSON_OPTIONS)!;
}