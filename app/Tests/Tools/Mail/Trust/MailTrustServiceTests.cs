using System.Collections.Concurrent;

using AIStudio.AIOperations.MailTrust;
using AIStudio.Provider;
using AIStudio.Tools;
using AIStudio.Tools.Mail.Trust;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks how AI Studio checks a mail: who sees it, what reaches the model, what is stored, and what happens when something fails.
/// </summary>
[TestFixture]
public sealed class MailTrustServiceTests
{
    private const string STRANGER = "prize@stranger.example";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private CheckedMailbox mailbox = null!;

    [SetUp]
    public async Task CreateMailboxAsync() => this.mailbox = await CheckedMailbox.CreateAsync();

    [TearDown]
    public async Task DeleteMailboxAsync() => await this.mailbox.DisposeAsync();

    [Test]
    public async Task ACheckIsKnownAfterward()
    {
        using var receiver = new RatedMailsReceiver();
        var mail = await this.mailbox.StoreAsync("appointment", "jane@partner.example", header: CheckedMailbox.CONFIRMED);
        Assert.That(await this.mailbox.ReadKnownAsync(mail), Is.Null, "Nobody checks a mail unasked.");

        var outcome = await this.mailbox.CheckAsync(mail);
        var known = await this.mailbox.ReadKnownAsync(mail);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(MailTrustIssue.NONE));
            Assert.That(outcome.Assessment!.Level, Is.EqualTo(MailTrustLevel.NO_WARNING_SIGNS));
            Assert.That(known!.Level, Is.EqualTo(MailTrustLevel.NO_WARNING_SIGNS));
            Assert.That(known.Rating!.Reasons, Is.EqualTo(new[] { "The mail only confirms an appointment." }));
            Assert.That(known.Rating.ProviderName, Is.EqualTo("Instance 1"));
            Assert.That(known.Rating.ModelName, Is.EqualTo("test-model"));
            Assert.That(receiver.Mails, Is.EqualTo(new[] { mail }));
        }
    }

    /// <summary>
    /// Checks that a model which a mail talked round changes nothing.
    /// </summary>
    [Test]
    public async Task APersuadedModelDoesNotMakeAStrangerHarmless()
    {
        var stranger = await this.mailbox.StoreAsync("prize", STRANGER);
        var imitator = await this.mailbox.StoreAsync("invoice", "jane@partnеr.example");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.mailbox.CheckAsync(stranger)).Assessment!.Level, Is.EqualTo(MailTrustLevel.UNCLEAR));
            Assert.That((await this.mailbox.CheckAsync(imitator)).Assessment!.Level, Is.EqualTo(MailTrustLevel.SUSPICIOUS), "The domain has a Cyrillic letter.");
        }
    }

    [Test]
    public async Task TheFactsFollowWhatTheUserDoes()
    {
        var mail = await this.mailbox.StoreAsync("offer", "bob@shop-1.example", header: "Authentication-Results: mx.home.example; dmarc=pass header.from=shop-1.example");
        await this.mailbox.CheckAsync(mail);
        Assert.That((await this.mailbox.ReadKnownAsync(mail))!.Level, Is.EqualTo(MailTrustLevel.HARDLY_ANY_WARNING_SIGNS), "The user never wrote there.");

        await this.mailbox.StoreAsync("order", "john@home.example", to: "bob@shop-1.example", folders: [CheckedMailbox.SENT]);
        this.mailbox.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.That((await this.mailbox.ReadKnownAsync(mail))!.Level, Is.EqualTo(MailTrustLevel.HARDLY_ANY_WARNING_SIGNS), "Whom the user knows is read once a minute.");

        this.mailbox.Clock.Advance(TimeSpan.FromSeconds(31));
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.mailbox.ReadKnownAsync(mail))!.Level, Is.EqualTo(MailTrustLevel.NO_WARNING_SIGNS));
            Assert.That(this.mailbox.Operation.Requests, Has.Count.EqualTo(1), "No model is asked again for that.");
        }
    }

    [Test]
    public async Task EveryTextPassesTheFilter()
    {
        const string PASSAGE = CheckedMailbox.SUSPICIOUS_PASSAGE;
        const string MARKER = FakeRuntime.REDACTION_MARKER;
        this.mailbox.Answer = static () => MailTrustResult.Answered(MailTrustLevel.SUSPICIOUS, [$"It says {PASSAGE}."]);
        var mail = await this.mailbox.StoreAsync("trick", STRANGER, $"Name {PASSAGE}", subject: $"Subject {PASSAGE}", body: $"Body {PASSAGE}", attachment: $"{PASSAGE}.docm");

        await using var scope = this.mailbox.GuardService.BeginAction();
        var outcome = await this.mailbox.Service.CheckAsync(mail, null, false, scope, TOKEN);

        var request = this.mailbox.Operation.Requests.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailTrustOperation.WriteUserPrompt(request), Does.Not.Contain(PASSAGE));
            Assert.That(request.Mail.Subject, Is.EqualTo($"Subject {MARKER}"));
            Assert.That(request.Mail.From.Single(), Is.EqualTo($"Name {MARKER} <{STRANGER}>"));
            Assert.That(request.Mail.Text, Is.EqualTo($"Body {MARKER}"));
            Assert.That(request.Mail.Attachments.Single(), Is.EqualTo($"{MARKER}.docm"));
            Assert.That(request.Facts.Signals.Single(signal => signal.Kind is MailTrustSignalKind.RISKY_ATTACHMENT).Subject, Is.EqualTo($"{MARKER}.docm"));
            Assert.That(outcome.Assessment!.Rating!.Reasons, Is.EqualTo(new[] { $"It says {MARKER}." }));
            Assert.That((await this.mailbox.ReadKnownAsync(mail))!.Rating!.Reasons, Is.EqualTo(new[] { $"It says {MARKER}." }), "What is stored is filtered as well.");
            Assert.That(scope.PendingResults, Is.Not.Empty, "The user learns about it with the action of the caller.");
        }
    }

    [Test]
    public async Task OnlyTheBeginningOfALongMailReachesTheModelButAllOfItsLinksDo()
    {
        var body = $"{new string('x', MailTrustService.MAX_TEXT_CHARACTERS)}\n\n[Here](https://far-below.example/login)";
        await this.mailbox.CheckAsync(await this.mailbox.StoreAsync("long", STRANGER, body: body));

        var mail = this.mailbox.Operation.Requests.Single().Mail;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mail.Text, Has.Length.EqualTo(MailTrustService.MAX_TEXT_CHARACTERS + "...".Length));
            Assert.That(mail.IsTextCut, Is.True);
            Assert.That(mail.LinkServers, Is.EqualTo(new[] { "far-below.example" }));
        }
    }

    [Test]
    public async Task AProviderBelowTheMailboxNeverSeesAMail()
    {
        this.mailbox.Change(static mailbox => mailbox with { ConfidenceLevel = ConfidenceLevel.NONE });
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        var outcome = await this.mailbox.CheckAsync(mail);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(MailTrustIssue.NO_PROVIDER), "A mailbox without an allowed level is closed to everybody.");
            Assert.That(outcome.Assessment!.Facts.WroteToSender, Is.False, "What AI Studio finds out by itself needs no provider.");
            Assert.That(outcome.Assessment.Level, Is.Null);
            Assert.That(this.mailbox.Operation.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task OwnMailsAreNotChecked()
    {
        var sent = await this.mailbox.StoreAsync("own", "john@home.example", to: "jane@partner.example", folders: [CheckedMailbox.SENT, CheckedMailbox.ALL_MAILS]);
        var toMyself = await this.mailbox.StoreAsync("note", "john@home.example", folders: [CheckedMailbox.SENT, CheckedMailbox.INBOX]);
        var forged = await this.mailbox.StoreAsync("forged", "john@home.example");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.mailbox.CheckAsync(sent)).Issue, Is.EqualTo(MailTrustIssue.OWN_MAIL));
            Assert.That((await this.mailbox.CheckAsync(toMyself)).Issue, Is.EqualTo(MailTrustIssue.NONE));
            Assert.That((await this.mailbox.CheckAsync(forged)).Issue, Is.EqualTo(MailTrustIssue.NONE), "Anybody may write the address of the user into a mail.");
        }
    }

    [Test]
    public async Task AKnownRatingIsEnoughForWhoeverSaysSo()
    {
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        await this.mailbox.CheckAsync(mail);
        var outcome = await this.mailbox.Service.CheckAsync(mail, null, true, null, TOKEN);
        Assert.That(this.mailbox.Operation.Requests, Has.Count.EqualTo(1));

        await this.mailbox.CheckAsync(mail);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Assessment!.Rating, Is.Not.Null);
            Assert.That(this.mailbox.Operation.Requests, Has.Count.EqualTo(2), "A click asks anew.");
        }
    }

    [Test]
    public async Task WhoeverAsksMeanwhileSharesTheAnswer()
    {
        var mayAnswer = new TaskCompletionSource();
        this.mailbox.Answer = () =>
        {
            mayAnswer.Task.Wait(TimeSpan.FromSeconds(10));
            return MailTrustResult.Answered(MailTrustLevel.UNCLEAR, ["A reason."]);
        };

        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        var checks = new[] { this.mailbox.CheckAsync(mail), this.mailbox.CheckAsync(mail) };
        await Task.Delay(500);
        mayAnswer.SetResult();
        var outcomes = await Task.WhenAll(checks);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcomes.Select(outcome => outcome.Issue), Is.All.EqualTo(MailTrustIssue.NONE));
            Assert.That(this.mailbox.Operation.Requests, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AModelWithoutAUsableAnswerIsAskedOnceMore()
    {
        var answers = new Queue<MailTrustResult>([MailTrustResult.NotAnswered("No JSON."), MailTrustResult.Answered(MailTrustLevel.UNCLEAR, ["A reason."]), MailTrustResult.NotAnswered("No JSON."), MailTrustResult.NotAnswered("No JSON.")]);
        this.mailbox.Answer = answers.Dequeue;
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        var otherMail = await this.mailbox.StoreAsync("other", STRANGER);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.mailbox.CheckAsync(mail)).Issue, Is.EqualTo(MailTrustIssue.NONE));
            Assert.That((await this.mailbox.CheckAsync(otherMail)).Issue, Is.EqualTo(MailTrustIssue.NO_USABLE_ANSWER));
            Assert.That(await this.mailbox.ReadKnownAsync(otherMail), Is.Null);
            Assert.That(answers, Is.Empty);
        }
    }

    [Test]
    public async Task AFailingProviderTellsWhyAndLeavesNothingBehind()
    {
        this.mailbox.Answer = static () => throw new ProviderRequestException(ProviderRequestFailureReason.TOO_MANY_REQUESTS, "The provider is overloaded.");
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        var outcome = await this.mailbox.CheckAsync(mail);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(MailTrustIssue.PROVIDER_FAILED));
            Assert.That(outcome.ProviderMessage, Is.EqualTo("The provider is overloaded."));
            Assert.That(outcome.Assessment!.Level, Is.Null);
            Assert.That(await this.mailbox.ReadKnownAsync(mail), Is.Null);
        }
    }

    [Test]
    public async Task AMailWhichIsGoneOrNotAllowedIsNotFound()
    {
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        await this.mailbox.CheckAsync(mail);
        Assert.That((await this.mailbox.CheckAsync(mail with { MailId = "unknown" })).Issue, Is.EqualTo(MailTrustIssue.MAIL_NOT_FOUND));

        this.mailbox.Settings.ConfigurationData.MailboxSettings.AllowOnlyOrganizationMailServers = true;
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.mailbox.CheckAsync(mail)).Issue, Is.EqualTo(MailTrustIssue.MAIL_NOT_FOUND), "The organization allows only its own servers.");
            Assert.That(await this.mailbox.ReadKnownAsync(mail), Is.Null);
        }
    }

    [Test]
    public async Task TheLogNamesNothingOfAMail()
    {
        this.mailbox.Answer = static () => MailTrustResult.Answered(MailTrustLevel.PROBABLY_FRAUD, ["It wants your password."]);
        await this.mailbox.CheckAsync(await this.mailbox.StoreAsync("prize", STRANGER, "Prize Office", subject: "You won a car", body: "See [here](https://evil.example)."));
        this.mailbox.Answer = static () => throw new ProviderRequestException(ProviderRequestFailureReason.TOO_MANY_REQUESTS, "You won a car");
        await this.mailbox.CheckAsync(await this.mailbox.StoreAsync("second", STRANGER, "Prize Office", subject: "You won a car"));

        var log = string.Join('\n', this.mailbox.Log.Entries.Select(entry => $"{entry.Message} {entry.Exception}"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(log, Does.Contain(CheckedMailbox.ID).And.Contain("PROBABLY_FRAUD"));
            foreach (var secret in new[] { "stranger", "Prize", "car", "evil", "password", CheckedMailbox.NAME })
                Assert.That(log, Does.Not.Contain(secret));
        }
    }

    /// <summary>
    /// Collects the mails whose rating the message bus announces.
    /// </summary>
    private sealed class RatedMailsReceiver : IMessageBusReceiver, IDisposable
    {
        private readonly ConcurrentQueue<SourceMailLocation> mails = new();

        public RatedMailsReceiver()
        {
            MessageBus.INSTANCE.RegisterComponent(this);
            MessageBus.INSTANCE.ApplyFilters(this, [], [Event.MAIL_TRUST_RATED]);
        }

        public IReadOnlyList<SourceMailLocation> Mails => [..this.mails];

        public void Dispose() => MessageBus.INSTANCE.Unregister(this);

        public Task ProcessMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data)
        {
            if (data is SourceMailLocation mail)
                this.mails.Enqueue(mail);

            return Task.CompletedTask;
        }

        public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data) => Task.FromResult(MessageBusAnswer<TResult>.NONE);
    }
}