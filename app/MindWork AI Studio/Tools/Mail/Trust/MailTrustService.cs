using System.Text.RegularExpressions;

using AIStudio.AIOperations;
using AIStudio.AIOperations.MailTrust;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Checks a mail for warning signs of a fraud, and tells what an earlier check found.
/// </summary>
/// <remarks>
/// AI Studio first looks at the mail by itself, see MailTrustFactFinder. Then a model reads it and rates the warning signs, see
/// MailTrustOperation. The facts and the signs the model found limit how good the level can be, see MailTrustLimits, so a mail
/// cannot talk its way out.
/// Nobody checks a mail unasked: the user clicks, or the model of a chat calls the tool.<br/><br/>
///
/// Only what the model thought is stored, since it costs time and money. The facts are worked out anew every time: they
/// change as soon as the user writes to somebody. Everything comes from the index, and nothing here opens a link or asks a
/// server. The log never names a subject, an address, a domain, or a reason.<br/><br/>
///
/// One instance serves the whole app. Whoever asks for the same mail while a model still reads it waits for that request, see
/// SharedRequests.
/// </remarks>
public sealed partial class MailTrustService(SettingsManager settingsManager, DatabaseClientProvider databaseClientProvider, AIOperationProviderResolver providerResolver, IAIOperation<MailTrustRequest, MailTrustResult> operation, PromptInjectionGuardService guardService, ILogger<MailTrustService> logger)
{
    /// <summary>
    /// The version of what AI Studio asks the model. Raise it whenever older ratings no longer compare with new ones, e.g.,
    /// after a new level; all mails then count as not rated.
    /// </summary>
    internal const int RATING_VERSION = 2;

    /// <summary>
    /// How much of the text the model reads. What a fraud wants stands at the beginning, and long mails are mostly newsletters.
    /// </summary>
    internal const int MAX_TEXT_CHARACTERS = 20_000;

    private const int MAX_ADDRESSES = 10;
    private const int MAX_LINK_SERVERS = 30;
    private const int MAX_ATTACHMENTS = 30;

    private readonly SharedRequests<string, MailTrustResult> runningRatings = new();

    /// <summary>
    /// Opens the index. The tests bring one of their own.
    /// </summary>
    internal Func<CancellationToken, Task<IndexStoreClient>> OpenIndexAsync { get; init; } = databaseClientProvider.GetIndexStoreAsync;

    /// <summary>
    /// Works out whom the user knows. The tests bring one with a clock of their own.
    /// </summary>
    internal MailboxKnowledgeReader KnowledgeReader { get; init; } = new(TimeProvider.System);

    /// <summary>
    /// The providers which may rate a mail, besides the one of the AI task: the one of the chat, then the app-wide default.
    /// </summary>
    /// <remarks>
    /// The minimum confidence of the AI task applies to all of them, and each has to reach what the mailbox demands, which
    /// closes a mailbox without an allowed level to every provider.
    /// </remarks>
    /// <param name="chatProviderId">The ID of the provider of the chat; null or empty for none.</param>
    /// <param name="mailbox">The mailbox of the mail.</param>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The options.</returns>
    public static AIOperationProviderOptions GetProviderOptions(string? chatProviderId, DataSourceMailbox mailbox, SettingsManager settingsManager) => new()
    {
        FallbackProviderIds = [chatProviderId, settingsManager.AppDefaultProviderId],
        OwnMinimumConfidenceAppliesToFallbacks = true,
        CheckProvider = provider => provider.GetConfidenceLevel(settingsManager).AllowsMailboxConfidenceLevel(mailbox.ConfidenceLevel) ? AIOperationProviderIssue.NONE : AIOperationProviderIssue.NOT_ALLOWED_FOR_CONTENT,
    };

    /// <summary>
    /// Finds the mailbox of a mail, as long as AI Studio may show its mails.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <returns>The mailbox, or null when it is not there, its preview is switched off, or the organization does not allow its server.</returns>
    public DataSourceMailbox? FindMailbox(string mailboxId)
    {
        if (!settingsManager.HasMailbox(mailboxId))
            return null;

        var mailbox = settingsManager.ConfigurationData.Mailboxes.First(mailbox => mailbox.Id == mailboxId);
        return MailServerPolicy.Read(settingsManager).IsAllowed(mailbox.Host) ? mailbox : null;
    }

    /// <summary>
    /// Tells in advance which provider would rate the mails of a mailbox, and thus receive them.
    /// </summary>
    /// <param name="chatProviderId">The ID of the provider of the chat; null or empty for none.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <returns>The choice, with the reasons why the others were not chosen.</returns>
    public AIOperationProviderChoice PreviewProvider(string? chatProviderId, DataSourceMailbox mailbox) =>
        providerResolver.Preview(MailTrustOperation.GetProviderSettings(settingsManager), mailbox.ConfidenceLevel, GetProviderOptions(chatProviderId, mailbox, settingsManager));

    /// <summary>
    /// Reads what is known about mails which a model rated before. No model is asked.
    /// </summary>
    /// <remarks>
    /// On a thread of its own, since SQLite works synchronously behind its async methods. Mails without a rating cost next to
    /// nothing, since AI Studio works out the facts only for the others.
    /// </remarks>
    /// <param name="mails">The mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What is known about the rated mails. Any other mail is left out.</returns>
    public Task<IReadOnlyDictionary<SourceMailLocation, MailTrustAssessment>> ReadKnownAsync(IReadOnlyCollection<SourceMailLocation> mails, CancellationToken token) => Task.Run(() => this.ReadKnownCoreAsync(mails, token), token);

    private async Task<IReadOnlyDictionary<SourceMailLocation, MailTrustAssessment>> ReadKnownCoreAsync(IReadOnlyCollection<SourceMailLocation> mails, CancellationToken token)
    {
        var assessments = new Dictionary<SourceMailLocation, MailTrustAssessment>();
        IndexStoreClient? indexStore = null;
        foreach (var mailsOfMailbox in mails.GroupBy(mail => mail.MailboxId, StringComparer.Ordinal))
        {
            if (this.FindMailbox(mailsOfMailbox.Key) is not { } mailbox)
                continue;

            indexStore ??= await this.OpenIndexAsync(token);
            var ratings = await indexStore.GetMailTrustRatingsAsync(mailbox.Id, mailsOfMailbox.Select(mail => mail.MailId).ToHashSet(StringComparer.Ordinal), RATING_VERSION, token);
            foreach (var (mailId, rating) in ratings)
                if (await indexStore.GetMailAsync(mailbox.Id, mailId, token) is { } mail)
                    assessments[new(mailbox.Id, mailId)] = new(await this.FindFactsAsync(indexStore, mailbox, mail, token), rating);
        }

        return assessments;
    }

    /// <summary>
    /// Checks a mail for warning signs, and stores what the model thought of it.
    /// </summary>
    /// <remarks>
    /// When it stored a rating, it sends Event.MAIL_TRUST_RATED with the SourceMailLocation of the mail. Without one, the
    /// outcome still holds what AI Studio found out by itself, as long as it could read the mail.
    /// </remarks>
    /// <param name="mail">The mail.</param>
    /// <param name="chatProviderId">The ID of the provider of the chat; null or empty for none.</param>
    /// <param name="usesKnownRating">Whether a stored rating is enough, so that a model is asked only when there is none.</param>
    /// <param name="parentScope">The action the check belongs to, which reports what the filter removed, or null for an action of its own.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What came out of it.</returns>
    public Task<MailTrustOutcome> CheckAsync(SourceMailLocation mail, string? chatProviderId, bool usesKnownRating, PromptInjectionReportingScope? parentScope, CancellationToken token) => Task.Run(() => this.CheckCoreAsync(mail, chatProviderId, usesKnownRating, parentScope, token), token);

    private async Task<MailTrustOutcome> CheckCoreAsync(SourceMailLocation mail, string? chatProviderId, bool usesKnownRating, PromptInjectionReportingScope? parentScope, CancellationToken token)
    {
        if (this.FindMailbox(mail.MailboxId) is not { } mailbox)
            return new(MailTrustIssue.MAIL_NOT_FOUND, null);

        var indexStore = await this.OpenIndexAsync(token);
        if (!indexStore.IsAvailable)
            return new(MailTrustIssue.INDEX_NOT_AVAILABLE, null);

        if (await MailboxRetrievalService.ReadMailAsync(indexStore, [mailbox], mail.MailId, token) is not { } reading)
            return new(MailTrustIssue.MAIL_NOT_FOUND, null);

        if (IsFromUser(reading))
            return new(MailTrustIssue.OWN_MAIL, null);

        var facts = await this.FindFactsAsync(indexStore, mailbox, reading.Mail, token);
        if (usesKnownRating && (await indexStore.GetMailTrustRatingsAsync(mailbox.Id, [mail.MailId], RATING_VERSION, token)).TryGetValue(mail.MailId, out var knownRating))
            return new(MailTrustIssue.NONE, new(facts, knownRating));

        // Nobody filters, and reports, what no provider may see:
        if (!this.PreviewProvider(chatProviderId, mailbox).HasProvider)
            return new(MailTrustIssue.NO_PROVIDER, new(facts, null));

        await using var reportingScope = guardService.BeginAction(within: parentScope);
        var request = await this.CreateRequestAsync(reading, facts, reportingScope);
        var choice = providerResolver.Resolve(operation, request, MailTrustOperation.GetProviderSettings(settingsManager), GetProviderOptions(chatProviderId, mailbox, settingsManager));
        if (!choice.HasProvider)
            return new(MailTrustIssue.NO_PROVIDER, new(facts, null));

        var provider = choice.Provider;
        MailTrustResult result;
        try
        {
            var key = string.Join('|', mail.MailId, reading.Mail.MailHash, provider.Id, provider.Model.Id, request.Language);
            result = await this.runningRatings.RunAsync(key, sharedToken => this.RateAsync(request, provider, sharedToken), token);
        }
        catch (ProviderRequestException exception)
        {
            // Without the exception: a provider may repeat parts of the request in its message.
            logger.LogWarning("The provider did not rate a mail. MailboxId={MailboxId}, Provider={Provider}, Reason={Reason}", mailbox.Id, provider.UsedLLMProvider, exception.FailureReason);
            return new(MailTrustIssue.PROVIDER_FAILED, new(facts, null), exception.UserMessage);
        }

        if (result.Level is not { } level)
            return new(MailTrustIssue.NO_USABLE_ANSWER, new(facts, null));

        var rating = new MailTrustRating(level, await this.FilterReasonsAsync(result.Reasons, mailbox, reportingScope), provider.InstanceName, provider.Model.ToString(), DateTimeOffset.UtcNow);
        var assessment = new MailTrustAssessment(facts, rating);
        logger.LogInformation("Checked a mail for warning signs. MailboxId={MailboxId}, Level={Level}, RatedLevel={RatedLevel}, SignalCount={SignalCount}, Provider={Provider}", mailbox.Id, assessment.Level, level, facts.Signals.Count, provider.UsedLLMProvider);

        // The mail may have left the mailbox meanwhile. The user still gets the answer they asked for:
        if (await indexStore.StoreMailTrustRatingAsync(mailbox.Id, mail.MailId, reading.Mail.MailHash, RATING_VERSION, rating, token))
            await MessageBus.INSTANCE.SendMessage(null, Event.MAIL_TRUST_RATED, mail);

        return new(MailTrustIssue.NONE, assessment);
    }

    /// <summary>
    /// Asks the model, and once more when it gave no usable answer.
    /// </summary>
    /// <remarks>
    /// Now and then, a model breaks the JSON it is asked for, and the same request may succeed the next time. A provider which
    /// refuses the request throws, so it is not asked again.
    /// </remarks>
    private async Task<MailTrustResult> RateAsync(MailTrustRequest request, AIStudio.Settings.Provider provider, CancellationToken token)
    {
        var context = new AIOperationContext(provider);
        var result = await operation.RunAsync(request, context, token);

        // An operation which was canceled answers like one whose model did not:
        token.ThrowIfCancellationRequested();
        if (result.IsAnswered)
            return result;

        logger.LogInformation("The AI operation '{OperationId}' asks the model once more, because its first answer was not usable.", operation.Id);
        result = await operation.RunAsync(request, context, token);
        token.ThrowIfCancellationRequested();
        return result;
    }

    private async Task<MailTrustFacts> FindFactsAsync(IndexStoreClient indexStore, DataSourceMailbox mailbox, MailRecord mail, CancellationToken token)
    {
        var knowledge = await this.KnowledgeReader.ReadAsync(indexStore, mailbox, token);
        var answerRecipients = await indexStore.GetAnswerRecipientsAsync(mailbox.Id, mail.MessageId, token);
        return MailTrustFactFinder.Find(mail, MailViewReader.ReadHeaders(mail), knowledge, answerRecipients);
    }

    /// <summary>
    /// Whether the user wrote a mail, so that there is nothing to check.
    /// </summary>
    /// <remarks>
    /// The server put it among the sent mails or the drafts. The folders in which a server only repeats the mails of other
    /// folders say nothing. A mail which also lies anywhere else arrived there: the user may have sent it to themselves.
    /// </remarks>
    /// <param name="reading">The mail.</param>
    internal static bool IsFromUser(MailReading reading)
    {
        var specialUses = reading.MailboxFolders
            .Where(folder => reading.Mail.Locations.Any(location => location.FolderPath == folder.Path))
            .Select(folder => folder.SpecialUse)
            .Where(specialUse => specialUse is not (MailFolderSpecialUse.ALL or MailFolderSpecialUse.FLAGGED or MailFolderSpecialUse.IMPORTANT))
            .ToList();

        return specialUses.Count > 0 && specialUses.All(specialUse => specialUse is MailFolderSpecialUse.SENT or MailFolderSpecialUse.DRAFTS);
    }

    /// <summary>
    /// Puts together what the model reads about a mail, and filters all of it for prompt injections in one request.
    /// </summary>
    private async Task<MailTrustRequest> CreateRequestAsync(MailReading reading, MailTrustFacts facts, PromptInjectionReportingScope reportingScope)
    {
        var mail = reading.Mail;
        var body = mail.Parts.FirstOrDefault(part => part.Kind is MailPartKind.BODY)?.Text ?? string.Empty;
        var texts = new MailTexts();

        var subject = texts.Add(reading.Summary.Subject, reading.Mailbox);
        var text = texts.Add(body.Shorten(MAX_TEXT_CHARACTERS), reading.Mailbox);
        var factTexts = AddNames(facts.TextsOfMail);
        var senders = AddNames(AddressesOf(MailAddressRole.FROM));
        var answerAddresses = AddNames(AddressesOf(MailAddressRole.REPLY_TO));
        var recipients = AddNames(AddressesOf(MailAddressRole.TO, MailAddressRole.CC));
        var linkServers = AddNames(MailLinkReader.Find(body).Select(link => link.Server).Distinct(StringComparer.Ordinal).Take(MAX_LINK_SERVERS));
        var attachments = AddNames(mail.Parts.Where(part => part.Kind is MailPartKind.ATTACHMENT).Select(part => part.Name).Where(name => name.Length > 0).Take(MAX_ATTACHMENTS));
        await texts.SanitizeAsync(guardService, reportingScope);

        var ratedMail = new RatedMail
        {
            Subject = texts[subject],
            From = Filtered(senders),
            ReplyTo = Filtered(answerAddresses),
            Recipients = Filtered(recipients),
            Received = MailToolResults.FormatTime(mail.ReceivedAtUtc, TimeZoneInfo.Local),
            LinkServers = Filtered(linkServers),
            Attachments = Filtered(attachments),
            Text = texts[text],
            IsTextCut = body.Length > MAX_TEXT_CHARACTERS,
        };

        return new(facts.WithFilteredTexts(Filtered(factTexts)), ratedMail, (await settingsManager.GetActiveLanguagePlugin()).LangName, reading.Mailbox.ConfidenceLevel);

        IEnumerable<string> AddressesOf(params MailAddressRole[] roles) => mail.Addresses.Where(address => roles.Contains(address.Role)).Select(MailToolResults.FormatAddress).Take(MAX_ADDRESSES);

        List<int> AddNames(IEnumerable<string> names) => names.Select(name => texts.AddName(name, reading.Mailbox)).ToList();

        List<string> Filtered(IEnumerable<int> indices) => indices.Select(index => texts[index]).ToList();
    }

    /// <summary>
    /// Filters the reasons for prompt injections, since the model read the mail and another one may read the reasons.
    /// </summary>
    private async Task<IReadOnlyList<string>> FilterReasonsAsync(IReadOnlyList<string> reasons, DataSourceMailbox mailbox, PromptInjectionReportingScope reportingScope)
    {
        var source = PromptInjectionSource.MailContent(mailbox.Name);
        var filteredReasons = await guardService.SanitizeAsync(reasons.Select(reason => new PromptInjectionText(reason, source)).ToList(), reportingScope);

        // The index stores one reason per line:
        return filteredReasons.Select(reason => WhiteSpace().Replace(reason, " ")).ToList();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}