using System.Text.Json.Nodes;

using AIStudio.AIOperations.MailTrust;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.Mail.Trust;
using AIStudio.Tools;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that the tools which find and read mails tell the model what an earlier check said about a mail.
/// </summary>
/// <remarks>
/// Without it, a model would answer from a mail which the user already knows to be a fraud, as if nothing were wrong with it.
/// </remarks>
[TestFixture]
public sealed class KnownMailRatingTests
{
    private const string STRANGER = "prize@stranger.example";
    private const string WARNING_LEVEL = "warning_level";

    private CheckedMailbox mailbox = null!;

    [SetUp]
    public async Task CreateMailboxAsync() => this.mailbox = await CheckedMailbox.CreateAsync();

    [TearDown]
    public async Task DeleteMailboxAsync() => await this.mailbox.DisposeAsync();

    [Test]
    public async Task ASearchNamesTheLevelOfACheckedMailOnly()
    {
        var checkedMail = await this.mailbox.StoreAsync("checked", STRANGER);
        var otherMail = await this.mailbox.StoreAsync("unchecked", STRANGER);
        await this.CheckAsync(checkedMail, MailTrustLevel.PROBABLY_FRAUD);

        var mails = (await this.SearchAsync(checkedMail, otherMail)).ToDictionary(mail => mail["mail_id"]!.GetValue<string>(), StringComparer.Ordinal);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mails.Keys, Is.EquivalentTo(new[] { checkedMail.MailId, otherMail.MailId }));
            Assert.That(mails[checkedMail.MailId][WARNING_LEVEL]!.GetValue<string>(), Is.EqualTo("PROBABLY_FRAUD"));
            Assert.That(mails[otherMail.MailId].ContainsKey(WARNING_LEVEL), Is.False, "Nobody checked this one, and the model has to be able to tell.");
            Assert.That(this.mailbox.Operation.Requests, Has.Count.EqualTo(1), "A search has no mail checked.");
        }
    }

    [Test]
    public async Task ReadingAMailNamesTheLevelOnceItWasChecked()
    {
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        var tool = new ReadMailTool(this.mailbox.Settings, this.mailbox.RetrievalService, this.mailbox.Service, this.mailbox.GuardService, NullLogger<ReadMailTool>.Instance);
        var arguments = $$"""{"mail_id":"{{mail.MailId}}"}""";
        var before = await this.RunAsync(tool, arguments);
        await this.CheckAsync(mail, MailTrustLevel.SUSPICIOUS);
        var after = await this.RunAsync(tool, arguments);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before.ContainsKey(WARNING_LEVEL), Is.False);
            Assert.That(after[WARNING_LEVEL]!.GetValue<string>(), Is.EqualTo("SUSPICIOUS"));
            Assert.That(this.mailbox.Operation.Requests, Has.Count.EqualTo(1), "Reading a mail has nobody check it.");
        }
    }

    /// <summary>
    /// What a model finds harmless stays unclear as long as nobody knows the sender, and the other tools have to say so as well.
    /// </summary>
    [Test]
    public async Task TheLevelIsTheOneTheUserSees()
    {
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        await this.CheckAsync(mail, MailTrustLevel.NO_WARNING_SIGNS);

        var result = await this.RunAsync(new ReadMailTool(this.mailbox.Settings, this.mailbox.RetrievalService, this.mailbox.Service, this.mailbox.GuardService, NullLogger<ReadMailTool>.Instance), $$"""{"mail_id":"{{mail.MailId}}"}""");

        Assert.That(result[WARNING_LEVEL]!.GetValue<string>(), Is.EqualTo("UNCLEAR"));
    }

    /// <summary>
    /// Lists the mails as Search Mails does once the index found them.
    /// </summary>
    private async Task<IReadOnlyList<JsonObject>> SearchAsync(params SourceMailLocation[] mails)
    {
        var summaries = await this.mailbox.Index.GetMailSummariesAsync(CheckedMailbox.ID, mails.Select(mail => mail.MailId).ToList(), CancellationToken.None);
        var page = new MailSearchPage(summaries.Select(summary => new MailSearchHit(summary, null)).ToList(), false, []);
        var search = new MailboxSearch(this.mailbox.Settings.ConfigurationData.Mailboxes.Single(), null, null, null, FolderIsMissing: false, MailSyncDecision.NOT_NEEDED);
        await using var reportingScope = this.mailbox.GuardService.BeginAction();
        var result = await SearchMailsTool.SearchAsync([search], 1, (_, _) => SearchMailsTool.AddKnownLevelsAsync(page, CheckedMailbox.ID, this.mailbox.Service, CancellationToken.None), this.mailbox.GuardService, reportingScope, TimeZoneInfo.Utc);
        return result.Outcomes.Single().Mails;
    }

    private async Task CheckAsync(SourceMailLocation mail, MailTrustLevel level)
    {
        this.mailbox.Answer = () => MailTrustResult.Answered(level, ["A reason."]);
        await this.mailbox.CheckAsync(mail);
    }

    private async Task<JsonObject> RunAsync(IToolImplementation tool, string arguments)
    {
        var result = await tool.ExecuteAsync(Arguments(arguments), new ToolExecutionContext
        {
            Definition = tool.GetDefinition(),
            ChatThread = new ChatThread(),
            Provider = new NoProvider(),
            ProviderConfidence = ConfidenceLevel.HIGH,
            SettingsManager = this.mailbox.Settings,
            SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        });

        return result.JsonContent!.AsObject();
    }
}