using AIStudio.AIOperations.MailTrust;
using AIStudio.Components;
using AIStudio.Provider;
using AIStudio.Tests.Tools.Mail;
using AIStudio.Tests.Tools.Mail.Trust;
using AIStudio.Tools;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.Services.Indexing;

using MudBlazor;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks how the user has a mail checked for warning signs, below an answer and in the viewer, and what they see of it.
/// </summary>
/// <remarks>
/// How a mail is checked stands in MailTrustServiceTests.
/// </remarks>
[TestFixture]
public sealed class MailTrustDisplayTests
{
    private const string STRANGER = "prize@stranger.example";
    private const string UNCHECKED = "Check this mail for warning signs of a fraud";

    private CheckedMailbox mailbox = null!;
    private AppComponentRenderer renderer = null!;

    [SetUp]
    public async Task CreateMailboxAsync()
    {
        this.mailbox = await CheckedMailbox.CreateAsync();
        this.renderer = new(mailTrust: this.mailbox.Service);
        this.renderer.UseMailboxes(CheckedMailbox.ID);
    }

    [TearDown]
    public async Task DeleteMailboxAsync()
    {
        await this.renderer.DisposeAsync();
        await this.mailbox.DisposeAsync();
    }

    [Test]
    public async Task OnlyMailsOfferTheCheckAndTheirSymbolShowsAKnownLevel()
    {
        this.Answer(MailTrustLevel.SUSPICIOUS);
        var checkedMail = await this.mailbox.StoreAsync("checked", STRANGER);
        var otherMail = await this.mailbox.StoreAsync("other", STRANGER);
        await this.mailbox.CheckAsync(checkedMail);

        var html = await this.renderer.RenderAsync<SourcesList>(ParametersOf(SourceOf(checkedMail), SourceOf(otherMail), new Source("Bericht", "https://example.org/bericht", SourceOrigin.TOOL)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Descriptions, Is.EqualTo(new[] { "Check for warning signs: Suspicious", UNCHECKED }));
            Assert.That(ShowsIcon(html, AppIcons.MAIL_TRUST_SUSPICIOUS), Is.True);
            Assert.That(ShowsIcon(html, AppIcons.MAIL_TRUST), Is.True);
        }
    }

    [Test]
    public async Task ACardNamesWhoReceivesTheMailBeforeAnythingIsSent()
    {
        const string CHAT_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";
        this.mailbox.AddProvider(CHAT_PROVIDER_ID, LLMProviders.SELF_HOSTED);
        this.Answer(MailTrustLevel.PROBABLY_FRAUD, "The mail wants your password.", "It names <a href=\"https://evil.example\">a link</a>.");
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);

        var parameters = ParametersOf(SourceOf(mail));
        parameters[nameof(SourcesList.ChatProviderIdFunc)] = () => CHAT_PROVIDER_ID;
        await this.renderer.RenderAsync<SourcesList>(parameters, async () =>
        {
            await this.OpenCardAsync();
            var cardBefore = TextOf(await this.renderer.RenderPopoverAsync());
            using (Assert.EnterMultipleScope())
            {
                Assert.That(cardBefore, Does.Contain("For the check, AI Studio sends the mail to the model 'test-model' of the provider 'Instance 2'."));
                Assert.That(cardBefore, Does.Contain("Check this mail").And.Not.Contain("What AI Studio found out"));
                Assert.That(this.mailbox.Operation.Requests, Is.Empty, "The first click only opens the card.");
            }

            await this.CheckAsync();
            var cardAfter = await this.renderer.RenderPopoverAsync();
            var text = TextOf(cardAfter);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.mailbox.Operation.ProviderIds, Is.EqualTo(new[] { CHAT_PROVIDER_ID }));
                Assert.That(text, Does.Contain("Probably fraud").And.Contain("This mail looks like an attempt to deceive you."));
                Assert.That(text, Does.Contain("The mail wants your password."));
                Assert.That(text, Does.Contain("by the model 'test-model' of the provider 'Instance 2'"));
                Assert.That(text, Does.Contain("The rating may be wrong").And.Contain("Check again"));
                Assert.That(cardAfter, Does.Not.Contain("<a "), "A model which read the mail wrote the reasons.");
            }
        });
    }

    [Test]
    public async Task ARatingFromElsewhereShowsUpInTheListByItself()
    {
        this.Answer(MailTrustLevel.SUSPICIOUS);
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        await this.renderer.RenderAsync<SourcesList>(ParametersOf(SourceOf(mail)), async () =>
        {
            Assert.That(this.Descriptions, Is.EqualTo(new[] { UNCHECKED }));

            // As the model of a chat does with the tool:
            await this.mailbox.CheckAsync(mail);
            await this.WaitForAsync("Check for warning signs: Suspicious");

            this.Answer(MailTrustLevel.PROBABLY_FRAUD);
            await this.mailbox.CheckAsync(mail);
            await this.WaitForAsync("Check for warning signs: Probably fraud");
        });
    }

    [Test]
    public async Task AFailedCheckSaysWhyAndKeepsTheEarlierRating()
    {
        this.Answer(MailTrustLevel.SUSPICIOUS, "It is in a hurry.");
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        await this.mailbox.CheckAsync(mail);

        this.mailbox.Answer = static () => throw new ProviderRequestException(ProviderRequestFailureReason.TOO_MANY_REQUESTS, "Instance 1 is overloaded.");
        var text = await this.CheckInListAsync(mail);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("The AI model which was to rate this mail failed, so nobody rated its content. Instance 1 is overloaded."));
            Assert.That(text, Does.Contain("Suspicious").And.Contain("It is in a hurry."));
        }
    }

    /// <summary>
    /// The user hears that the mail goes nowhere, and still learns what AI Studio found out by itself.
    /// </summary>
    [Test]
    public async Task WithoutAProviderTheCardShowsOnlyTheFindings()
    {
        this.mailbox.Settings.ConfigurationData.Providers.Clear();
        var mail = await this.mailbox.StoreAsync("prize", "jane@p\u0430rtner.example");

        var text = await this.CheckInListAsync(mail);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.mailbox.Operation.Requests, Is.Empty);
            Assert.That(text, Does.Contain("None of your AI models may read this mail").And.Contain("sends the mail nowhere"));
            Assert.That(text, Does.Contain("Suspicious"), "A forged domain speaks for itself.");
            Assert.That(text, Does.Contain("The domain 'p\u0430rtner.example (xn--prtner-3nf.example)' looks like 'partner.example', which you know, but it is another one."));
            Assert.That(text, Does.Not.Contain("What the AI model says about it").And.Not.Contain("Rated on"));
        }
    }

    [Test]
    public async Task TheCardSaysWhenTheFindingsWeighMoreThanTheModel()
    {
        this.Answer(MailTrustLevel.NO_WARNING_SIGNS, "The mail only confirms an appointment.");
        var text = await this.CheckInListAsync(await this.mailbox.StoreAsync("appointment", STRANGER));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Unclear"));
            Assert.That(text, Does.Contain("Going by the content alone, the AI model chose the level 'No warning signs'. What AI Studio found out weighs more."));
        }
    }

    [Test]
    public async Task AMailOfTheUserNeedsNoCheck()
    {
        var text = await this.CheckInListAsync(await this.mailbox.StoreAsync("own", "john@home.example", to: "jane@partner.example", folders: [CheckedMailbox.SENT]));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("You wrote this mail yourself, so there is nothing to check."));
            Assert.That(text, Does.Not.Contain("sends the mail").And.Not.Contain("Check again").And.Not.Contain("Check this mail"));
        }
    }

    /// <remarks>
    /// The server cannot be reached, so the viewer shows the mail from the index.
    /// </remarks>
    [Test]
    public async Task TheViewerShowsTheLevelNextToTheMail()
    {
        this.Answer(MailTrustLevel.SUSPICIOUS);
        var mail = await this.mailbox.StoreAsync("prize", STRANGER);
        await using var otherMailbox = await MailViewerTests.CreateSyncedAsync();
        var loader = new MailViewLoader(new SyncedMailboxAccess(otherMailbox) { Refusal = MailboxLeaseStatus.CONNECTION_FAILED }, this.mailbox.Index, mail.MailboxId, mail.MailId);
        var html = await this.renderer.RenderAsync<MailViewer>(new() { [nameof(MailViewer.Loader)] = loader, [nameof(MailViewer.Location)] = mail }, async () =>
        {
            var label = this.renderer.Find<MudButton>().First(button => button.StartIcon == AppIcons.MAIL_TRUST);
            await label.OnClick.InvokeAsync();
            Assert.That(TextOf(await this.renderer.RenderPopoverAsync()), Does.Contain("'Instance 1'"), "Without a chat, the default of the app checks the mail.");
            await this.CheckAsync();
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain("Check for warning signs: Suspicious"));
            Assert.That(ShowsIcon(html, AppIcons.MAIL_TRUST_SUSPICIOUS), Is.True);
        }

        Assert.That(TextOf(await this.renderer.RenderAsync<MailViewer>(new() { [nameof(MailViewer.Loader)] = loader })), Does.Not.Contain("warning signs"));
    }

    private IEnumerable<string?> Descriptions => this.renderer.Find<MudTooltip>().Select(tooltip => tooltip.Text).Where(text => text?.Contains("warning signs", StringComparison.Ordinal) is true);

    private void Answer(MailTrustLevel level, params string[] reasons) => this.mailbox.Answer = () => MailTrustResult.Answered(level, reasons.Length > 0 ? reasons : ["A reason."]);

    private static Source SourceOf(SourceMailLocation mail) => new("Mail", SourceExtensions.CreateMailSourceUrl(mail.MailboxId, mail.MailId), SourceOrigin.TOOL);

    private static Dictionary<string, object?> ParametersOf(params Source[] sources) => new() { [nameof(SourcesList.Sources)] = sources.ToList() };

    private Task OpenCardAsync() => this.renderer.Find<MudIconButton>().Single(button => button.Icon is AppIcons.MAIL_TRUST or AppIcons.MAIL_TRUST_SUSPICIOUS).OnClick.InvokeAsync();

    private Task CheckAsync() => this.renderer.Find<MailTrustCard>()[^1].OnCheck.InvokeAsync();

    /// <summary>
    /// Has a mail checked from the list of the sources, and returns what the card says afterward.
    /// </summary>
    private async Task<string> CheckInListAsync(SourceMailLocation mail)
    {
        var text = string.Empty;
        await this.renderer.RenderAsync<SourcesList>(ParametersOf(SourceOf(mail)), async () =>
        {
            await this.OpenCardAsync();
            await this.renderer.RenderPopoverAsync();
            await this.CheckAsync();
            text = TextOf(await this.renderer.RenderPopoverAsync());
        });

        return text;
    }

    /// <summary>
    /// Waits for what the message bus brings, which nobody can await.
    /// </summary>
    private async Task WaitForAsync(string description)
    {
        const int MOST_ATTEMPTS = 250;
        for (var attempt = 0; attempt < MOST_ATTEMPTS && !this.Descriptions.Contains(description); attempt++)
            await Task.Delay(TimeSpan.FromMilliseconds(20));

        Assert.That(this.Descriptions, Is.EqualTo(new[] { description }));
    }
}