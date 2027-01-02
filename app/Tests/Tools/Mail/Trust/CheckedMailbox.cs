using AIStudio.AIOperations;
using AIStudio.AIOperations.MailTrust;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.AIOperations;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tests.Tools.Web;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// A mailbox in an index of its own, whose mails a test lets AI Studio check.
/// </summary>
/// <remarks>
/// FakeRuntime filters, and the test says what the model answers, so no model takes part. The user is john@home.example. They
/// wrote to jane@partner.example, and the server signs its results as mx.home.example.
/// </remarks>
internal sealed class CheckedMailbox : IAsyncDisposable
{
    public const string ID = "0c3f9b52-7d4e-4a1b-9e6f-2b8c5d7a1e40";
    public const string NAME = "Postfach ä 日本";
    public const string PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    public const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";
    public const string INBOX = "INBOX";
    public const string SENT = "Sent";
    public const string ALL_MAILS = "All Mail";
    public const string CONFIRMED = "Authentication-Results: mx.home.example; spf=pass smtp.mailfrom=partner.example; dmarc=pass header.from=partner.example";

    /// <summary>
    /// How many mails teach AI Studio how the server signs its results.
    /// </summary>
    private const int MAILS_TO_LEARN_FROM = 12;

    private static readonly CancellationToken TOKEN = CancellationToken.None;
    private static readonly DateTimeOffset NOW = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeRuntime runtime = new(SUSPICIOUS_PASSAGE);
    private readonly DatabaseClientProvider databaseClientProvider = new(null!, NullLoggerFactory.Instance);
    private readonly RustService rustService;
    private readonly TemporaryIndexStore store;
    private long nextUid = 1;

    private CheckedMailbox(TemporaryIndexStore store)
    {
        this.store = store;
        this.rustService = new(this.runtime);
        this.Settings = new(NullLogger<SettingsManager>.Instance, this.rustService);
        this.Settings.ConfigurationData.App.LanguageBehavior = LangBehavior.MANUAL;
        this.Settings.ConfigurationData.App.EnabledPreviewFeatures = [PreviewFeatures.PRE_RAG_2024, PreviewFeatures.PRE_MAILBOXES_2026];
        this.Settings.ConfigurationData.Mailboxes = [new DataSourceMailbox { Id = ID, Name = NAME, Username = "john@home.example", Host = "imap.home.example", ConfidenceLevel = ConfidenceLevel.MEDIUM, EmbeddingId = MailboxSync.EmbeddingProvider.Id }];
        this.Settings.ConfigurationData.EmbeddingProviders = [MailboxSync.EmbeddingProvider];
        this.AddProvider(PROVIDER_ID, LLMProviders.SELF_HOSTED);

        this.GuardService = new(this.rustService, this.Settings, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
        this.Operation = new(_ => this.Answer());
        this.Service = new(this.Settings, this.databaseClientProvider, new AIOperationProviderResolver(this.Settings, NullLogger<AIOperationProviderResolver>.Instance), this.Operation, this.GuardService, this.Log)
        {
            OpenIndexAsync = _ => Task.FromResult<IndexStoreClient>(this.store.Client),
            KnowledgeReader = new(this.Clock),
        };

        this.RetrievalService = new(this.Settings, this.databaseClientProvider, null!, NullLogger<MailboxRetrievalService>.Instance) { OpenIndexAsync = _ => Task.FromResult<IndexStoreClient>(this.store.Client) };
    }

    public SettingsManager Settings { get; }

    public PromptInjectionGuardService GuardService { get; }

    public PlayedAIOperation<MailTrustRequest, MailTrustResult> Operation { get; }

    public MailTrustService Service { get; }

    /// <summary>
    /// Reads the mails for the tools. It cannot search.
    /// </summary>
    public MailboxRetrievalService RetrievalService { get; }

    public ServiceLog Log { get; } = new();

    public ManualClock Clock { get; } = new();

    public IndexStoreClient Index => this.store.Client;

    /// <summary>
    /// What the model answers, or throws.
    /// </summary>
    public Func<MailTrustResult> Answer { get; set; } = static () => MailTrustResult.Answered(MailTrustLevel.NO_WARNING_SIGNS, ["The mail only confirms an appointment."]);

    public static async Task<CheckedMailbox> CreateAsync()
    {
        var mailbox = new CheckedMailbox(await TemporaryIndexStore.CreateAsync());
        await mailbox.Index.UpsertDataSourceAsync(ID, "MAILBOX", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", string.Empty, 3, TOKEN);
        foreach (var (folder, specialUse) in new[] { (INBOX, MailFolderSpecialUse.NONE), (SENT, MailFolderSpecialUse.SENT), (ALL_MAILS, MailFolderSpecialUse.ALL) })
            await mailbox.Index.UpsertMailFolderAsync(ID, new MailFolderRecord(folder, specialUse, 1, null, null, null, null, NOW), TOKEN);

        await mailbox.StoreAsync("sent", "john@home.example", to: "jane@partner.example", folders: [SENT]);
        for (var number = 1; number <= MAILS_TO_LEARN_FROM; number++)
            await mailbox.StoreAsync($"learned-{number}", $"sender@shop-{number}.example", header: "Authentication-Results: mx.home.example; spf=pass");

        return mailbox;
    }

    /// <summary>
    /// Adds a provider, which also becomes the default of the app when it is the first one.
    /// </summary>
    public void AddProvider(string id, LLMProviders llmProvider)
    {
        var providers = this.Settings.ConfigurationData.Providers;
        providers.Add(new AIStudio.Settings.Provider((uint)providers.Count + 1, id, $"Instance {providers.Count + 1}", llmProvider, new("test-model", null), IsSelfHosted: llmProvider is LLMProviders.SELF_HOSTED));
        if (providers.Count is 1)
            this.Settings.ConfigurationData.App.PreselectedProvider = id;
    }

    /// <summary>
    /// Changes the mailbox in the settings.
    /// </summary>
    public void Change(Func<DataSourceMailbox, DataSourceMailbox> change) => this.Settings.ConfigurationData.Mailboxes = [change(this.Settings.ConfigurationData.Mailboxes[0])];

    /// <summary>
    /// Stores a mail in the index.
    /// </summary>
    /// <param name="name">A name for the mail, which makes up its Message-ID.</param>
    /// <param name="from">The address of the sender.</param>
    /// <param name="senderName">The name of the sender.</param>
    /// <param name="to">The address of the recipient.</param>
    /// <param name="subject">The subject, or null for the name.</param>
    /// <param name="body">The text.</param>
    /// <param name="attachment">The name of an attachment, or null for none.</param>
    /// <param name="header">A header line which the server added, or null for none.</param>
    /// <param name="folders">The folders in which the mail lies, or null for the inbox.</param>
    /// <returns>Where the mail is.</returns>
    public async Task<SourceMailLocation> StoreAsync(string name, string from, string senderName = "", string to = "john@home.example", string? subject = null, string body = "Hello John.", string? attachment = null, string? header = null, string[]? folders = null)
    {
        List<MailPartRecord> parts =
        [
            new(MailPartKind.HEADERS, string.Empty, "text/rfc822-headers", 0, $"{header ?? "X-Nothing: to see"}\r\nFrom: {from}\r\nSubject: {name}\r\n\r\n", MailPartTextState.EXTRACTED),
            new(MailPartKind.BODY, string.Empty, "text/html", body.Length, body, MailPartTextState.EXTRACTED),
        ];

        if (attachment is not null)
            parts.Add(new(MailPartKind.ATTACHMENT, attachment, "application/pdf", 1024, null, MailPartTextState.EXTRACTED));

        var addresses = new[] { new MailAddressRecord(MailAddressRole.FROM, from, senderName), new MailAddressRecord(MailAddressRole.TO, to, string.Empty) };
        var locations = (folders ?? [INBOX]).Select(folder => new MailLocationRecord(folder, this.nextUid++, new MailFlags(true, false, false))).ToList();
        var mail = new MailRecord(string.Empty, $"{name}@example.org", string.Empty, [], NOW, NOW, MailImportance.NORMAL, MailEncryptionKind.NONE, "hash", NOW, addresses, parts, locations);
        return new(ID, await this.store.StoreMailAsync(ID, name, subject ?? name, body, mail));
    }

    /// <summary>
    /// Checks a mail as a click of the user does.
    /// </summary>
    public Task<MailTrustOutcome> CheckAsync(SourceMailLocation mail) => this.Service.CheckAsync(mail, null, false, null, TOKEN);

    public async Task<MailTrustAssessment?> ReadKnownAsync(SourceMailLocation mail) => (await this.Service.ReadKnownAsync([mail], TOKEN)).GetValueOrDefault(mail);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await this.store.DisposeAsync();
        this.databaseClientProvider.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    internal sealed class ServiceLog : LogRecorder, ILogger<MailTrustService>;
}