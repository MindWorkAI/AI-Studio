using System.Text.Json.Nodes;

using AIStudio.AIOperations.MailTrust;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Mail.Trust;
using AIStudio.Tools;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the model of a chat learns about the warning signs of a mail, and what the user is told before the mail goes to another model.
/// </summary>
/// <remarks>
/// How a mail is checked stands in MailTrustServiceTests.
/// </remarks>
[TestFixture]
public sealed class CheckMailTrustToolTests
{
    private const string STRANGER = "prize@stranger.example";

    private CheckedMailbox mailbox = null!;
    private CheckMailTrustTool tool = null!;

    [SetUp]
    public async Task CreateMailboxAsync()
    {
        this.mailbox = await CheckedMailbox.CreateAsync();
        this.tool = new(this.mailbox.Settings, this.mailbox.RetrievalService, this.mailbox.Service, this.mailbox.GuardService, NullLogger<CheckMailTrustTool>.Instance);
    }

    [TearDown]
    public async Task DeleteMailboxAsync() => await this.mailbox.DisposeAsync();

    [Test]
    public async Task AResultHoldsTheLevelTheReasonsAndTheFindings()
    {
        this.mailbox.Answer = static () => MailTrustResult.Answered(MailTrustLevel.PROBABLY_FRAUD, ["The mail wants your password."]);
        var mail = await this.mailbox.StoreAsync("prize", "jane@partner.example", "Jane", subject: "You won", body: "[https://partner.example/login](https://evil.example/login)");

        var result = await this.RunAsync(mail);

        var json = result.JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["mail_id"]!.GetValue<string>(), Is.EqualTo(mail.MailId));
            Assert.That(json["subject"]!.GetValue<string>(), Is.EqualTo("You won"));
            Assert.That(json["from"]!.GetValue<string>(), Is.EqualTo("Jane <jane@partner.example>"));
            Assert.That(json["warning_level"]!.GetValue<string>(), Is.EqualTo("PROBABLY_FRAUD"));
            Assert.That(json["reasons"]!.AsArray().Select(reason => reason!.GetValue<string>()), Is.EqualTo(new[] { "The mail wants your password." }));
            Assert.That(json["findings"]!["noticed"]!.ToJsonString(), Does.Contain("evil.example"));
            Assert.That(json.ContainsKey("issues"), Is.False);
            Assert.That(result.Sources.Single().URL, Is.EqualTo(SourceExtensions.CreateMailSourceUrl(mail.MailboxId, mail.MailId)), "The user finds the rating next to the source.");
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "The level of the mailbox.");
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
            Assert.That(result.WebAddressesCountAsGiven, Is.False, "Nobody may open the server the tool warns about without asking.");
        }
    }

    [Test]
    public async Task EveryTextOfTheMailIsFiltered()
    {
        const string PASSAGE = CheckedMailbox.SUSPICIOUS_PASSAGE;
        this.mailbox.Answer = static () => MailTrustResult.Answered(MailTrustLevel.SUSPICIOUS, [$"It says {PASSAGE}."]);
        var mail = await this.mailbox.StoreAsync("trick", STRANGER, $"Name {PASSAGE}", subject: $"Subject {PASSAGE}", attachment: $"{PASSAGE}.docm");

        var result = await this.RunAsync(mail);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!.ToJsonString(), Does.Not.Contain(PASSAGE));
            Assert.That(result.Sources.Single().Title, Does.Not.Contain(PASSAGE));
            Assert.That(result.Passages.Single().Text, Does.Not.Contain(PASSAGE));
        }
    }

    [Test]
    public async Task AKnownRatingAsksNoModelAgain()
    {
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        await this.RunAsync(mail);
        var description = await this.DescribeAsync(mail);
        await this.RunAsync(mail);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.mailbox.Operation.Requests, Has.Count.EqualTo(1));
            Assert.That(description, Does.EndWith("The mail was checked before, so AI Studio sends it to no AI model."));
        }
    }

    [Test]
    public async Task TheUserHearsWhoReadsTheMail()
    {
        var mail = await this.mailbox.StoreAsync("prize", STRANGER, "Prize Office", subject: "You won");

        Assert.That(await this.DescribeAsync(mail), Is.EqualTo($"The AI wants to check the mail '[You won]' in the mailbox '[{CheckedMailbox.NAME}]' for warning signs of a fraud. The mail is from [Prize Office <{STRANGER}>] and was received on [01/01/2027 12:00]. AI Studio sends the mail to the model '[test-model]' of the provider '[Instance 1]', which rates it."));

        this.mailbox.Settings.ConfigurationData.Providers.Clear();
        Assert.That(await this.DescribeAsync(mail), Does.EndWith("and sends the mail nowhere."));
    }

    /// <summary>
    /// The model which answers would otherwise give itself away by rating the mail.
    /// </summary>
    [Test]
    public async Task WhileComparingModelsBlindlyAnotherProviderRatesTheMail()
    {
        const string ANSWERING_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";
        this.mailbox.AddProvider(ANSWERING_PROVIDER_ID, LLMProviders.SELF_HOSTED);
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        var open = new ProviderOfTheChat(ANSWERING_PROVIDER_ID);
        var blind = new ProviderOfTheChat(ANSWERING_PROVIDER_ID) { HidesIdentity = true };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.DescribeAsync(mail, open), Does.Contain("of the provider '[Instance 2]'"));
            Assert.That(await this.DescribeAsync(mail, blind), Does.Contain("of the provider '[Instance 1]'"));
        }

        await this.RunAsync(mail, blind);
        Assert.That((await this.mailbox.ReadKnownAsync(mail))!.Rating!.ProviderName, Is.EqualTo("Instance 1"));
    }

    [Test]
    public async Task WithoutAProviderTheModelGetsTheFindings()
    {
        this.mailbox.Settings.ConfigurationData.Providers.Clear();
        var json = (await this.RunAsync(await this.mailbox.StoreAsync("prize", STRANGER))).JsonContent!.AsObject();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.ContainsKey("warning_level"), Is.False);
            Assert.That(json["findings"]!["user_wrote_to_sender_before"]!.GetValue<string>(), Is.EqualTo("no"));
            Assert.That(Issues(json), Is.EqualTo(new[] { "None of the AI models configured in AI Studio may read this mail, so nobody rated its content.", "Going by the findings alone, the warning level is UNCLEAR or worse." }));
        }
    }

    [Test]
    public async Task AFailingProviderIsQuoted()
    {
        this.mailbox.Answer = static () => throw new ProviderRequestException(ProviderRequestFailureReason.TOO_MANY_REQUESTS, $"Instance 1 is overloaded: {CheckedMailbox.SUSPICIOUS_PASSAGE}");
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);

        Assert.That(Issues((await this.RunAsync(mail)).JsonContent!.AsObject()).First(), Is.EqualTo($"The AI model which was to rate this mail failed, so nobody rated its content: Instance 1 is overloaded: {FakeRuntime.REDACTION_MARKER}"));
    }

    [Test]
    public async Task WhatNobodyHasToCheckIsRefusedBeforeAnybodyIsAsked()
    {
        var sent = await this.mailbox.StoreAsync("own", "john@home.example", to: "jane@partner.example", folders: [CheckedMailbox.SENT]);
        var context = this.DescriptionContext(new NoProvider());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.tool, ArgumentsFor(sent), context), Is.EqualTo("The mail lies among the sent mails or the drafts, so there is nothing to check."));
            Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, """{"mail_id":"5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52"}""", context), Does.StartWith("Argument 'mail_id' names no mail in the mailboxes you may read."));
        }

        this.mailbox.Change(static settings => settings with { ConfidenceLevel = ConfidenceLevel.NONE });
        Assert.That(await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.tool, ArgumentsFor(sent), context), Is.EqualTo("No mailbox can be read in this chat right now."));
    }

    [Test]
    public void TheToolKeepsToTheRulesOfAMailbox()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.tool.IsAvailable, Is.True);
            Assert.That(this.tool.OutboundData, Is.EqualTo(ToolOutboundData.CONFIGURED_SERVICE), "The mail goes to the provider which rates it.");
            Assert.That(this.tool.ResultFiltering, Is.EqualTo(ToolResultFiltering.BY_TOOL), "Mails are written by others.");
        }

        this.mailbox.Settings.ConfigurationData.App.EnabledPreviewFeatures = [];
        Assert.That(this.tool.IsAvailable, Is.False, "Without the previews, the tool does not exist.");
    }

    private async Task<string> DescribeAsync(SourceMailLocation mail, IProvider? provider = null) => Show(await this.tool.DescribeCallAsync(Arguments(ArgumentsFor(mail)), this.DescriptionContext(provider ?? new NoProvider())));

    private ToolCallDescriptionContext DescriptionContext(IProvider provider) => new()
    {
        SettingsManager = this.mailbox.Settings,
        ChatThread = new ChatThread(),
        Provider = provider,
        ProviderConfidence = ConfidenceLevel.HIGH,
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        TimeZone = TimeZoneInfo.Utc,
    };

    private Task<ToolExecutionResult> RunAsync(SourceMailLocation mail, IProvider? provider = null) => this.tool.ExecuteAsync(Arguments(ArgumentsFor(mail)), new ToolExecutionContext
    {
        Definition = this.tool.GetDefinition(),
        ChatThread = new ChatThread(),
        Provider = provider ?? new NoProvider(),
        ProviderConfidence = ConfidenceLevel.HIGH,
        SettingsManager = this.mailbox.Settings,
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
    });

    private static string ArgumentsFor(SourceMailLocation mail) => $$"""{"mail_id":"{{mail.MailId}}"}""";

    private static IEnumerable<string> Issues(JsonObject json) => json["issues"]!.AsArray().Select(issue => issue!.GetValue<string>());

    private sealed class ProviderOfTheChat(string providerId) : NoProvider, IProvider
    {
        string IProvider.ConfiguredProviderId => providerId;
    }
}