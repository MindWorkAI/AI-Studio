using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Plays the runtime for a test, so whatever goes through RustService can be checked without one.
/// </summary>
/// <remarks>
/// It reads files from the disk, filters prompt injections, and counts tokens, like the runtime, but
/// only as far as a test needs it: the one passage the test names is replaced by the marker of the
/// runtime wherever it occurs, in a file as well as in a text, and every few characters count as one
/// token. The answers are spelled out in the wire format of the
/// runtime, so a test fails as soon as the app stops understanding what the runtime actually sends.
/// </remarks>
/// <param name="suspiciousPassage">The passage the filter removes.</param>
internal sealed class FakeRuntime(string suspiciousPassage) : HttpMessageHandler
{
    /// <summary>
    /// What the runtime puts where it removed a passage.
    /// </summary>
    public const string REDACTION_MARKER = "[AI Studio removed suspicious content here]";

    /// <summary>
    /// How many characters the tokenizer counts as one token, about as many as a real one counts in English prose.
    /// </summary>
    public const int CHARACTERS_PER_TOKEN = 4;

    private readonly ConcurrentQueue<string> readFiles = new();
    private readonly ConcurrentQueue<int?> requestedCharacterLimits = new();
    private readonly ConcurrentQueue<string> filteredTexts = new();
    private readonly ConcurrentQueue<IReadOnlyList<string>> filteredBatches = new();
    private readonly ConcurrentQueue<string> filteredKinds = new();
    private readonly ConcurrentQueue<string> requestedSecrets = new();
    private readonly ConcurrentQueue<string> changedSecrets = new();

    /// <summary>
    /// The keys of the secrets the app asked the keyring for, in order, such as "tool::web_search::tavily.apiKey".
    /// </summary>
    /// <remarks>
    /// The test runtime keeps no keyring, so it answers each of these questions as the runtime
    /// answers when it cannot be reached: the secret stays unknown, as for somebody who never stored one.
    /// </remarks>
    public IReadOnlyList<string> RequestedSecrets => [..this.requestedSecrets];

    /// <summary>
    /// The keys of the secrets the app asked the keyring to store or to remove, in order.
    /// </summary>
    /// <remarks>
    /// The test runtime keeps no keyring, so it refuses each of these requests, see SendAsync.
    /// </remarks>
    public IReadOnlyList<string> ChangedSecrets => [..this.changedSecrets];

    /// <summary>
    /// The paths of the files the app asked to read, in order.
    /// </summary>
    public IReadOnlyList<string> ReadFiles => [..this.readFiles];

    /// <summary>
    /// The character limits the app sent along with the files it asked to read, in order, or null where it sent none.
    /// </summary>
    public IReadOnlyList<int?> RequestedCharacterLimits => [..this.requestedCharacterLimits];

    /// <summary>
    /// Splits each file into the pages of a document at this text, as the runtime sends a Word file, or null to send
    /// a text file.
    /// </summary>
    public string? PageBreak { get; set; }

    /// <summary>
    /// The texts the app asked to filter, in order, alone or as part of a batch.
    /// </summary>
    public IReadOnlyList<string> FilteredTexts => [..this.filteredTexts];

    /// <summary>
    /// The batches of texts the app asked to filter in one request each, in order.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> FilteredBatches => [..this.filteredBatches];

    /// <summary>
    /// The kinds of text the app named for each request to filter, in order, as the runtime spells them.
    /// </summary>
    public IReadOnlyList<string> FilteredKinds => [..this.filteredKinds];

    /// <summary>
    /// How long reading a file takes before its text arrives, for a test of a timeout.
    /// </summary>
    public TimeSpan ReadDelay { get; set; } = TimeSpan.Zero;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        switch (uri.AbsolutePath)
        {
            case "/retrieval/fs/extract":
                var query = HttpUtility.ParseQueryString(uri.Query);
                var path = query["path"] ?? string.Empty;
                int? maxCharacters = int.TryParse(query["max_characters"], NumberStyles.None, CultureInfo.InvariantCulture, out var limit) ? limit : null;
                this.readFiles.Enqueue(path);
                this.requestedCharacterLimits.Enqueue(maxCharacters);
                await Task.Delay(this.ReadDelay, cancellationToken);

                var content = await File.ReadAllTextAsync(path, cancellationToken);
                return Answer(this.StreamFile(query["stream_id"] ?? string.Empty, content, maxCharacters), "text/event-stream");

            case "/security/prompt-injection/sanitize":
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                {
                    var text = body.RootElement.GetProperty("text").GetString() ?? string.Empty;
                    this.filteredTexts.Enqueue(text);
                    this.filteredKinds.Enqueue(body.RootElement.GetProperty("kind").GetString() ?? string.Empty);

                    var filtered = this.Filter(text);
                    return Answer(JsonSerializer.Serialize(ToResponse(filtered)), "application/json");
                }

            case "/security/prompt-injection/sanitize-batch":
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                {
                    var texts = body.RootElement.GetProperty("texts").EnumerateArray().Select(text => text.GetString() ?? string.Empty).ToList();
                    this.filteredBatches.Enqueue(texts);
                    this.filteredKinds.Enqueue(body.RootElement.GetProperty("kind").GetString() ?? string.Empty);
                    foreach (var text in texts)
                        this.filteredTexts.Enqueue(text);

                    return Answer(JsonSerializer.Serialize(new { results = texts.Select(text => ToResponse(this.Filter(text))) }), "application/json");
                }

            case "/secrets/get":
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                {
                    this.requestedSecrets.Enqueue(body.RootElement.GetProperty("destination").GetString() ?? string.Empty);
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                }

            // The test runtime keeps no keyring, so storing or removing a secret fails, as when the runtime cannot be reached:
            case "/secrets/store":
            case "/secrets/delete":
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                {
                    this.changedSecrets.Enqueue(body.RootElement.GetProperty("destination").GetString() ?? string.Empty);
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }

            case "/tokenizer/count":
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                {
                    var text = body.RootElement.GetProperty("text").GetString() ?? string.Empty;
                    return Answer(JsonSerializer.Serialize(new { success = true, token_count = CountTokens(text), message = string.Empty, stored_path = string.Empty }), "application/json");
                }

            default:
                return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    /// <summary>
    /// The events the runtime sends for a file: its filtered text, then what the filter removed.
    /// </summary>
    /// <remarks>
    /// Without a limit, a text file goes as one line, as far as the tests need it. With a limit, it goes line by line, as
    /// the runtime sends it, until the lines fill the limit; the notice that the file holds more follows, if it does. The
    /// runtime counts each line with the line break the app adds, and a line of nothing but whitespace not at all, see
    /// CharacterBudget in runtime/src/file_data.rs. Pages, see PageBreak, go and count the same way.
    /// </remarks>
    private string StreamFile(string streamId, string content, int? maxCharacters)
    {
        var parts = this.PageBreak is { } pageBreak ? content.Split(pageBreak) : maxCharacters is null ? [content] : LinesOf(content);
        var events = new StringBuilder();
        var findings = new List<object>();
        var spent = 0;
        var isShortened = false;
        for (var index = 0; index < parts.Length; index++)
        {
            if (spent >= maxCharacters)
            {
                isShortened = parts.Skip(index).Any(part => !string.IsNullOrWhiteSpace(part));
                break;
            }

            var filtered = this.Filter(parts[index]);
            findings.AddRange(filtered.Findings);
            AppendEvent(new { content = filtered.Text, stream_id = streamId, metadata = this.MetadataOf(index + 1) });
            if (!string.IsNullOrWhiteSpace(filtered.Text))
                spent += filtered.Text.Length + 1;
        }

        if (isShortened)
            AppendEvent(new { content = string.Empty, stream_id = streamId, metadata = new { Error = new { code = "CONTENT_SHORTENED", message = "Reading stopped at the character limit of the app, before the end of the content.", page_number = (int?)null, detected_format = (string?)null } } });

        if (findings.Count > 0)
            AppendEvent(new { content = string.Empty, stream_id = streamId, metadata = new { PromptInjection = new { findings, redacted_count = findings.Count } } });

        return events.ToString();

        void AppendEvent(object sseEvent) => events.Append("data: ").Append(JsonSerializer.Serialize(sseEvent)).Append("\n\n");
    }

    /// <summary>
    /// The metadata of the line or page with this number.
    /// </summary>
    private object MetadataOf(int number) => this.PageBreak is null
        ? new { Text = new { line_number = number } }
        : new { Document = new { page_number = number, page_is_exact = true, image = (object?)null } };

    /// <summary>
    /// The lines of a text as the runtime reads them: split at each line feed, without a carriage return before it, and
    /// without an empty line after the last line feed.
    /// </summary>
    private static string[] LinesOf(string content)
    {
        var lines = content.Split('\n');
        for (var index = 0; index < lines.Length - 1; index++)
            lines[index] = lines[index].EndsWith('\r') ? lines[index][..^1] : lines[index];

        return content.EndsWith('\n') || content.Length == 0 ? lines[..^1] : lines;
    }

    private FilteredText Filter(string text)
    {
        var occurrences = text.Split(suspiciousPassage).Length - 1;
        var findings = Enumerable.Repeat<object>(new { rule_id = "instruction_override", category = "override", snippet = suspiciousPassage }, occurrences).ToArray();
        return new(text.Replace(suspiciousPassage, REDACTION_MARKER, StringComparison.Ordinal), findings);
    }

    /// <summary>
    /// Counts the tokens of a text the way the tokenizer of FakeRuntime does.
    /// </summary>
    public static int CountTokens(string text) => (text.Length + CHARACTERS_PER_TOKEN - 1) / CHARACTERS_PER_TOKEN;

    private static object ToResponse(FilteredText filtered) => new { sanitized_text = filtered.Text, findings = filtered.Findings, redacted_count = filtered.Findings.Length };

    private static HttpResponseMessage Answer(string body, string mediaType) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    /// <summary>
    /// A text after the filter, with one finding per removed passage in the wire format of the runtime.
    /// </summary>
    private sealed record FilteredText(string Text, object[] Findings);
}