using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// What the tests of the tools which change mailboxes share: the tools, a mailbox at a scripted mail server, and the calls.
/// </summary>
public abstract class MailboxChangeToolTestBase : ToolRegistryTestBase
{
    private ToolLog log = null!;

    /// <summary>
    /// How far the calls of the test have got.
    /// </summary>
    protected List<ToolProgress> Progress { get; } = [];

    private protected LogRecorder Log => this.log;

    [SetUp]
    public void ForgetEarlierCalls()
    {
        this.Progress.Clear();
        this.log = new();
    }

    /// <summary>
    /// Creates a mailbox which is in the index, and which the tools of this test offer.
    /// </summary>
    private protected async Task<ChangeableMailbox> CreateMailboxAsync(int mailCount = 0, Func<DataSourceMailbox, DataSourceMailbox>? change = null)
    {
        var mailbox = await ChangeableMailbox.CreateAsync(mailCount: mailCount);
        mailbox.Configure(change ?? (settings => settings));
        await mailbox.SyncAsync();
        this.Offer(mailbox);
        return mailbox;
    }

    private protected void Offer(ChangeableMailbox mailbox)
    {
        mailbox.Configure(settings => settings with { ConfidenceLevel = ConfidenceLevel.MEDIUM });
        var data = this.SettingsManager.ConfigurationData;
        data.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        data.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
        data.EmbeddingProviders.Add(MailboxSync.EmbeddingProvider);
        data.Mailboxes.Add(mailbox.Sync.Configured!.Value);
    }

    private protected MarkMailsTool CreateMarkTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, this.log);

    private protected MoveMailsTool CreateMoveTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, this.log);

    private protected DeleteMailsTool CreateDeleteTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, this.log);

    private protected CreateMailFolderTool CreateFolderCreationTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, mailbox.FolderService, this.log);

    private protected RenameMailFolderTool CreateFolderRenamingTool(ChangeableMailbox mailbox) => new(this.SettingsManager, this.CreateRetrievalService(), mailbox.Service, mailbox.FolderService, this.log);

    // Finding the mailboxes a provider may read needs none of its other services:
    private MailboxRetrievalService CreateRetrievalService() => new(this.SettingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance);

    private protected ToolCallDescriptionContext DescriptionContext(ChangeableMailbox mailbox, ConfidenceLevel confidence = ConfidenceLevel.HIGH) =>
        Context(chatThread: new ChatThread { ChatId = mailbox.ChatId }, confidence: confidence, settingsManager: this.SettingsManager);

    /// <param name="mailbox">The mailbox.</param>
    /// <param name="tool">The tool.</param>
    /// <param name="confirmation">What the user agreed to, or null when nobody asked.</param>
    private protected ToolExecutionContext RunContext(ChangeableMailbox mailbox, IToolImplementation tool, ToolCallDescription? confirmation) => new()
    {
        Definition = tool.GetDefinition(),
        ChatThread = new ChatThread { ChatId = mailbox.ChatId },
        Provider = new NoProvider(),
        ProviderConfidence = ConfidenceLevel.HIGH,
        SettingsManager = this.SettingsManager,
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        ConfirmedCall = confirmation is null ? null : new ProposedToolCall("{}", tool.ApprovalRequirement, confirmation, null),
        ReportProgress = this.Progress.Add,
    };

    /// <summary>
    /// What a result says went differently than asked for.
    /// </summary>
    /// <param name="description">The part of the result which holds the issues.</param>
    protected static IEnumerable<string> Issues(JsonNode description) => description["issues"]!.AsArray().Select(issue => issue!.GetValue<string>());

    private sealed class ToolLog : LogRecorder, ILogger<MarkMailsTool>, ILogger<MoveMailsTool>, ILogger<DeleteMailsTool>, ILogger<CreateMailFolderTool>, ILogger<RenameMailFolderTool>;
}