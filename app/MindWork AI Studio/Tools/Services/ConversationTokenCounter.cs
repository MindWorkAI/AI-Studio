using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.Databases;

namespace AIStudio.Tools.Services;

//
// Inside the namespace on purpose. A "Provider" written here would otherwise be the namespace
// AIStudio.Provider, which every namespace below AIStudio sees before it sees a file's aliases.
//
using Provider = AIStudio.Settings.Provider;

/// <summary>
/// Counts what a conversation takes out of a model's context window.
/// </summary>
/// <remarks>
/// Asked from the chat while somebody types, so what it must not do is as important as what it
/// does. Every document is read and measured once and then remembered, because extracting a
/// thousand-page PDF on each keystroke would be unusable. The conversation so far is remembered the
/// same way, so typing measures the sentence being typed rather than the whole chat again.
///
/// The numbers are estimates and are shown as such, unless a provider reported what the
/// conversation so far cost. Unless somebody configured the model's own tokenizer for their
/// provider, the built-in one does the counting, and two tokenizers disagree by a few percent on
/// prose and by more than that on code.
/// </remarks>
public sealed class ConversationTokenCounter(RustService rustService, DatabaseClientProvider databaseClientProvider, ILogger<ConversationTokenCounter> logger)
{
    /// <summary>
    /// How much text goes into one counting request.
    /// </summary>
    /// <remarks>
    /// The same bound the rest of the app uses when it hands text to the tokenizer. Longer
    /// conversations are counted in several pieces and added up, which costs a handful of special
    /// tokens per piece -- a rounding error against a window of hundreds of thousands.
    /// </remarks>
    private const int CHUNK_SIZE = RustService.MAX_TOKEN_COUNT_REQUEST_TEXT_LENGTH;

    /// <summary>
    /// What separates the parts of a key.
    /// </summary>
    /// <remarks>
    /// A character which cannot occur in a path, a tokenizer name or a hash, so that no two
    /// different keys can be spelled the same way by accident. Written as an escape rather than as
    /// the character itself: a source file carrying a raw zero byte is a binary file as far as Git
    /// is concerned, and stops being reviewable.
    /// </remarks>
    private const string KEY_SEPARATOR = "\0";

    private readonly ConcurrentDictionary<string, int> counted = new(StringComparer.Ordinal);

    /// <summary>
    /// What the texts which were still being written cost during the previous count.
    /// </summary>
    /// <remarks>
    /// One run's worth, replaced by the next -- so at most the draft, the answer being streamed, and
    /// the tool conversation of the running request stand in here. It exists for the case where nothing about them changed: a draft somebody left
    /// standing while they think would otherwise be measured again on every heartbeat, and that is a
    /// call to the tokenizer for an answer we already have.
    /// </remarks>
    private IReadOnlyDictionary<string, int> stillGrowing = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>
    /// Counts what the next request would carry.
    /// </summary>
    /// <param name="provider">The configured provider, which decides both the tokenizer and the window.</param>
    /// <param name="parts">What the conversation would send, collected beforehand.</param>
    /// <param name="reported">
    /// What a provider counted for the request behind the last answer, where its report still
    /// describes this conversation. Together with that answer, it replaces everything the app would
    /// otherwise estimate about the conversation so far.
    /// </param>
    /// <param name="token">Ends the counting when nobody needs the answer anymore.</param>
    /// <returns>What the conversation costs, or that nothing could be counted.</returns>
    public async Task<ConversationTokens> CountAsync(Provider provider, ConversationParts parts, ReportedHistory reported, CancellationToken token = default)
    {
        if (provider.UsedLLMProvider is LLMProviders.NONE)
            return ConversationTokens.UNAVAILABLE;

        var profile = provider.GetModelProfile();
        var previouslyGrowing = this.stillGrowing;
        var growing = new Dictionary<string, int>(StringComparer.Ordinal);
        var historyTokens = 0;
        var toolTokens = 0;
        int draftTokens;

        try
        {
            if (reported.IsKnown)
            {
                //
                // Where a provider has said what this conversation cost, that number replaces the
                // estimate of everything but the last answer. It is the exact one of the two, and
                // it covers the same ground: the system prompt, the tools, every message which has
                // been sent, and their attachments -- which is why none of those has to be read.
                //
                // The last answer is counted as the text it is sent as, not taken from the report:
                // ReportedHistory says why the provider's number for it is the wrong one. It is a
                // finished text of the conversation, so the cache mostly has it already.
                //
                historyTokens = reported.PromptTokens + await this.CountTextAsync(provider, reported.LastAnswer, token);
            }
            else
            {
                foreach (var text in parts.Texts)
                    historyTokens += await this.CountTextAsync(provider, text, token);

                foreach (var text in parts.GrowingTexts)
                    historyTokens += await this.MeasureGrowingAsync(provider, text, previouslyGrowing, growing, token);

                foreach (var text in parts.ToolConversation)
                    toolTokens += await this.MeasureGrowingAsync(provider, text, previouslyGrowing, growing, token);

                foreach (var document in parts.Documents)
                    historyTokens += await this.CountDocumentAsync(provider, document, token);

                // The tools' share is part of the conversation, and it is named as a share of it:
                historyTokens += toolTokens;
            }

            draftTokens = await this.MeasureGrowingAsync(provider, parts.DraftText, previouslyGrowing, growing, token);
            foreach (var document in parts.DraftDocuments)
                draftTokens += await this.CountDocumentAsync(provider, document, token);
        }
        catch (OperationCanceledException)
        {
            return ConversationTokens.UNAVAILABLE;
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not count the tokens of this conversation.");
            return ConversationTokens.UNAVAILABLE;
        }

        this.stillGrowing = growing;
        return new()
        {
            IsKnown = true,
            HistoryTokens = historyTokens,
            ToolTokens = toolTokens,
            DraftTokens = draftTokens,
            IsEstimate = string.IsNullOrWhiteSpace(provider.TokenizerPath),
            HistoryIsReported = reported.IsKnown,
            Window = profile.Context,
            Images = parts.Images + parts.DraftImages,
            ImagesAreDescribed = parts.ImagesAreDescribed,
            DraftImages = parts.DraftImages,
            ImageLimits = profile.Images,
        };
    }

    /// <summary>
    /// Measures a text which is still being written, unless it has not changed since the last count.
    /// </summary>
    /// <remarks>
    /// A text which is still being written is measured whole every time rather than by its
    /// increment. Two counts meet at a token boundary, and adding up the pieces drifts further from
    /// the truth with every three seconds an answer goes on.
    /// </remarks>
    /// <param name="provider">The configured provider, which decides the tokenizer.</param>
    /// <param name="text">The text to measure.</param>
    /// <param name="previouslyGrowing">What the previous count measured.</param>
    /// <param name="growing">What this count measured, for the next one.</param>
    /// <param name="token">Ends the counting when nobody needs the answer anymore.</param>
    /// <returns>The tokens of the text.</returns>
    private async Task<int> MeasureGrowingAsync(Provider provider, string text, IReadOnlyDictionary<string, int> previouslyGrowing, Dictionary<string, int> growing, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var key = Key(provider, text);
        if (!previouslyGrowing.TryGetValue(key, out var known))
            known = await this.MeasureAsync(provider, text, token);

        growing[key] = known;
        return known;
    }

    /// <summary>
    /// Forgets everything counted so far.
    /// </summary>
    /// <remarks>
    /// Needed when a file changed behind our back in a way its size and time do not show, which is
    /// rare enough that nothing calls this today. It exists so that the cache has a way out other
    /// than restarting the app.
    /// </remarks>
    public void Forget()
    {
        this.counted.Clear();
        this.stillGrowing = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Counts one text, remembering the answer under a fingerprint of it.
    /// </summary>
    /// <remarks>
    /// This is what makes typing affordable. A message which was sent an hour ago says exactly what
    /// it said then, and its tokens are the same number every time -- so the whole conversation is
    /// measured once and every keystroke afterwards measures the sentence being written.
    ///
    /// Keyed by a hash rather than by the text, because the key of the cache would otherwise be a
    /// second copy of the whole conversation in memory. Hashing is not free, but it is two orders of
    /// magnitude cheaper than tokenizing the same bytes, so the trade pays for itself on the first
    /// repeat.
    ///
    /// The classic RAG process counts its passages here as well, see PassageBudget, so that they are
    /// counted with the same tokenizer as the rest of the conversation, and a passage which comes up
    /// with every message of a chat is counted once.
    /// </remarks>
    /// <param name="provider">The configured provider, which decides the tokenizer.</param>
    /// <param name="text">The text to count.</param>
    /// <param name="token">Ends the counting when nobody needs the answer anymore.</param>
    /// <returns>The tokens of the text.</returns>
    /// <exception cref="InvalidOperationException">The tokenizer did not answer.</exception>
    public async Task<int> CountTextAsync(Provider provider, string text, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var key = Key(provider, text);
        if (this.counted.TryGetValue(key, out var known))
            return known;

        var tokens = await this.MeasureAsync(provider, text, token);
        this.counted[key] = tokens;
        return tokens;
    }

    /// <summary>
    /// Measures one text without remembering the answer.
    /// </summary>
    /// <remarks>
    /// A text longer than one request is split. Cutting between characters rather than between
    /// words costs a token or two where the cut falls, which is the cheapest way to stay inside the
    /// bound without pretending to know the language.
    /// </remarks>
    private async Task<int> MeasureAsync(Provider provider, string text, CancellationToken token)
    {
        var tokens = 0;
        for (var start = 0; start < text.Length; start += CHUNK_SIZE)
            tokens += await this.AskTokenizerAsync(provider, text.Substring(start, Math.Min(CHUNK_SIZE, text.Length - start)), token);

        return tokens;
    }

    /// <summary>
    /// Under which name one text is remembered.
    /// </summary>
    /// <remarks>
    /// The tokenizer travels in the key: the same text counted for two providers is two different
    /// numbers, and handing one of them to the other would be wrong in exactly the case somebody
    /// switches providers to see whether their chat fits.
    /// </remarks>
    private static string Key(Provider provider, string text) => $"{provider.TokenizerPath}{KEY_SEPARATOR}{Fingerprint(text)}";

    /// <summary>
    /// A short, stable name for a piece of text.
    /// </summary>
    /// <remarks>
    /// The length travels along with the hash. Two texts colliding on the hash and agreeing on
    /// their length as well is not something which happens by accident, and nothing here is a
    /// security decision: the worst a collision could do is show a number which is a few tokens off.
    /// </remarks>
    private static string Fingerprint(string text) => $"{text.Length}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))}";

    /// <summary>
    /// Counts one document, reading it the first time and remembering it afterwards.
    /// </summary>
    /// <remarks>
    /// Of an image, only its stored texts count: its description, and what it contributes to its message.
    ///
    /// The key carries the tokenizer as well as the file: the same document counted for two
    /// providers is two different numbers, and handing one of them to the other would be wrong in
    /// exactly the case somebody switches providers to see whether their chat fits.
    /// </remarks>
    private async Task<int> CountDocumentAsync(Provider provider, FileAttachment document, CancellationToken token)
    {
        //
        // A document sent before goes out as the text it was stored with, see FileAttachment.ProvenanceId,
        // so that is what counts, whatever its file says by now. Without its entry, the request reads the
        // file instead, and so does the count:
        //
        var storedTokens = await this.CountStoredTextAsync(provider, document.ProvenanceId, token);
        if (document.IsImage)
            return (storedTokens ?? 0) + (await this.CountStoredTextAsync(provider, (document as FileAttachmentImage)?.AnswerProvenanceId, token) ?? 0);

        if (storedTokens is not null)
            return storedTokens.Value;

        var file = new FileInfo(document.FilePath);
        if (!file.Exists)
            return 0;

        var key = $"{provider.TokenizerPath}{KEY_SEPARATOR}{file.FullName}{KEY_SEPARATOR}{file.Length}{KEY_SEPARATOR}{file.LastWriteTimeUtc.Ticks}";
        if (this.counted.TryGetValue(key, out var known))
            return known;

        //
        // Read without telling the user about filtered passages. Nothing here is sent anywhere: the
        // text is measured and dropped, and the warning belongs to the moment the document actually
        // travels -- where it is still given.
        //
        var extraction = await rustService.ReadArbitraryFileData(document.FilePath, int.MaxValue, reportPromptInjections: false, token: token);
        if (!extraction.HasUsableContent)
        {
            //
            // A document which cannot be read is not sent either, so it costs nothing. Remembered
            // as zero so that a broken file is not read again on every keystroke.
            //
            logger.LogInformation("The attachment '{FilePath}' could not be read and is therefore counted as nothing.", document.FilePath);
            this.counted[key] = 0;
            return 0;
        }

        var tokens = await this.CountTextAsync(provider, extraction.Content, token);
        this.counted[key] = tokens;
        return tokens;
    }

    /// <summary>
    /// Counts a text which a chat received, by its entry in the provenance store.
    /// </summary>
    /// <remarks>
    /// The entry never changes, so its id is key enough. An answer waits for this count as well, e.g.,
    /// to learn how much a tool may return, so the wait for the store has a limit.
    /// </remarks>
    /// <param name="provider">The configured provider, which decides the tokenizer.</param>
    /// <param name="provenanceId">The id of the entry, or null when there is none.</param>
    /// <param name="token">Ends the counting when nobody needs the answer anymore.</param>
    /// <returns>The tokens of the text, or null without an entry or without the store.</returns>
    private async Task<int?> CountStoredTextAsync(Provider provider, Guid? provenanceId, CancellationToken token)
    {
        if (provenanceId is not { } id)
            return null;

        var key = $"{provider.TokenizerPath}{KEY_SEPARATOR}{id}";
        if (this.counted.TryGetValue(key, out var known))
            return known;

        if (await databaseClientProvider.TryGetProvenanceStoreAsync(token) is not { } store)
            return null;

        var entries = await store.GetEntriesAsync([id], token);
        if (!entries.TryGetValue(id, out var entry))
            return null;

        var tokens = await this.CountTextAsync(provider, entry.Content, token);
        this.counted[key] = tokens;
        return tokens;
    }

    private async Task<int> AskTokenizerAsync(Provider provider, string text, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var response = await rustService.GetTokenCount(provider, text, token);
        if (response is null || !response.Value.Success)
            throw new InvalidOperationException($"The tokenizer did not answer: {response?.Message}");

        return response.Value.TokenCount;
    }
}