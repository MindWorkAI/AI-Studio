using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    private readonly ConcurrentQueue<NameValueCollection> requestedParts = new();
    private readonly ConcurrentQueue<NameValueCollection> requestedSearches = new();
    private readonly ConcurrentQueue<PreparedAnswer> searchAnswers = new();
    private readonly ConcurrentQueue<string> computedTables = new();
    private readonly ConcurrentQueue<string> computedMatrices = new();
    private readonly ConcurrentQueue<string> shownPaths = new();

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
    /// The queries with which the app asked for a part of a file, in order, see RustService.ReadFilePartAsync.
    /// </summary>
    public IReadOnlyList<NameValueCollection> RequestedParts => [..this.requestedParts];

    /// <summary>
    /// The queries with which the app asked to search a file, in order, see RustService.SearchFileAsync.
    /// </summary>
    public IReadOnlyList<NameValueCollection> RequestedSearches => [..this.requestedSearches];

    /// <summary>
    /// Splits each file into the pages of a document at this text, as the runtime sends a Word file, or null to send
    /// a text file. A part of such a file counts exact pages, as those of a OneNote section.
    /// </summary>
    public string? PageBreak { get; set; }

    /// <summary>
    /// Reads each file as a workbook when set: a line which starts with this text starts a sheet, named by the rest of
    /// the line, and the lines below it are the rows of that sheet. Null reads a text file, or pages, see PageBreak.
    /// </summary>
    public string? SheetHeading { get; set; }

    /// <summary>
    /// The formulas behind the rows of each part of a workbook, as the runtime words them in JSON, or null when no part
    /// holds any. Like the runtime, the test runtime sends them only when the app asks for them.
    /// </summary>
    public string? FormulasOfPart { get; set; }

    /// <summary>
    /// The errors which the runtime reports with each part of a text file or of pages, in its wire format, see
    /// ContentStreamErrorDetails: a page it could not read, a notice about the file, or why it read nothing.
    /// </summary>
    public IReadOnlyList<string> ErrorsOfPart { get; set; } = [];

    /// <summary>
    /// How many formulas each sheet of every workbook holds, null for a sheet which the runtime cannot look through, or
    /// null when no file is a workbook. The test runtime sends them when the app asks to count formulas.
    /// </summary>
    public IReadOnlyList<int?>? FormulaCounts { get; set; }

    /// <summary>
    /// Whether a part of a file goes beyond the character limit of the app, as a broken runtime would send it.
    /// </summary>
    public bool IgnoresCharacterLimit { get; set; }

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
    /// Whether the first part of a text gets lost when the filter takes it apart, as a broken runtime would send it.
    /// </summary>
    public bool LosesFirstPart { get; set; }

    /// <summary>
    /// How long reading a file takes before its text arrives, for a test of a timeout.
    /// </summary>
    public TimeSpan ReadDelay { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Prepares the answer to the next search of a file, see RustService.SearchFileAsync.
    /// </summary>
    /// <remarks>
    /// The test runtime does not search: how the runtime finds the phrases, builds the excerpts, and filters them, its own
    /// tests check, see runtime/src/file_data/search.rs. A test spells out the answer in the wire format of the runtime
    /// instead, and each search takes the next one. A search without one fails as a route the runtime does not know.
    /// </remarks>
    /// <param name="body">The JSON the runtime answers with.</param>
    /// <param name="status">The status of the answer, such as 422 for a file the runtime does not search.</param>
    public void AnswerNextSearch(string body, HttpStatusCode status = HttpStatusCode.OK) => this.searchAnswers.Enqueue(new(status, body));

    /// <summary>
    /// What the runtime answers for each table with formulas, in its wire format, see RustService.ComputeFormulasAsync.
    /// Null fails as a route the runtime does not know.
    /// </summary>
    /// <remarks>
    /// The test runtime does not compute: how the runtime does, its own tests check, see
    /// runtime/src/spreadsheet_formulas/tests.rs.
    /// </remarks>
    public string? ComputedFormulas { get; set; }

    /// <summary>
    /// The tables with formulas the app asked to compute, in order, as JSON.
    /// </summary>
    public IReadOnlyList<string> ComputedTables => [..this.computedTables];

    /// <summary>
    /// What the runtime answers for each computation with a matrix, in its wire format, see RustService.ComputeWithMatrixAsync.
    /// Null fails as a route the runtime does not know.
    /// </summary>
    /// <remarks>
    /// The test runtime does not compute: how the runtime does, its own tests check, see
    /// runtime/src/mathematics/linear_algebra.rs and runtime/linear-algebra.
    /// </remarks>
    public string? ComputedMatrix { get; set; }

    /// <summary>
    /// The computations with a matrix the app asked for, in order, as JSON.
    /// </summary>
    public IReadOnlyList<string> ComputedMatrices => [..this.computedMatrices];

    /// <summary>
    /// The paths the app asked to show in the file manager, in order.
    /// </summary>
    public IReadOnlyList<string> ShownPaths => [..this.shownPaths];

    /// <summary>
    /// What the runtime answers when the app asks it to show a path in the file manager, in its wire format. The test
    /// runtime opens nothing.
    /// </summary>
    public string FileManagerAnswer { get; set; } = """{"success":true,"issue":""}""";

    /// <summary>
    /// The status of the answer when the app asks to show a path in the file manager.
    /// </summary>
    public HttpStatusCode FileManagerStatus { get; set; } = HttpStatusCode.OK;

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
                if (query["with_facts"] != "true")
                    return Answer(this.StreamFile(query["stream_id"] ?? string.Empty, content, maxCharacters), "text/event-stream");

                this.requestedParts.Enqueue(query);
                if (this.SheetHeading is { } sheetHeading)
                    return Answer(this.StreamWorkbookPart(query["stream_id"] ?? string.Empty, SheetsOf(content, sheetHeading), query), "text/event-stream");

                return Answer(this.StreamPart(query["stream_id"] ?? string.Empty, content, query), "text/event-stream");

            case "/retrieval/fs/outline":
                var outlineQuery = HttpUtility.ParseQueryString(uri.Query);
                var outlinePath = outlineQuery["path"] ?? string.Empty;
                this.readFiles.Enqueue(outlinePath);
                if (!File.Exists(outlinePath))
                    return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity) { Content = new StringContent(JsonSerializer.Serialize(new { code = "FILE_NOT_FOUND", message = "The file does not exist." }), Encoding.UTF8, "application/json") };

                if (outlineQuery["with_formula_counts"] == "true")
                    return this.FormulaCounts is { } formulaCounts
                        ? Answer(JsonSerializer.Serialize(new { format = "xlsx", unit = "row", entries = formulaCounts.Select((count, index) => new { title = $"Blatt {index + 1}", level = 1, formula_count = count }), has_more = false, findings = Array.Empty<object>(), redacted_count = 0 }), "application/json")
                        : new HttpResponseMessage(HttpStatusCode.UnprocessableEntity) { Content = new StringContent(JsonSerializer.Serialize(new { code = "NOT_A_VALID_SPREADSHEET", message = "The spreadsheet could not be opened." }), Encoding.UTF8, "application/json") };

                return Answer(this.OutlineOf(await File.ReadAllTextAsync(outlinePath, cancellationToken), outlineQuery), "application/json");

            case "/retrieval/fs/search":
                var searchQuery = HttpUtility.ParseQueryString(uri.Query);
                this.readFiles.Enqueue(searchQuery["path"] ?? string.Empty);
                this.requestedSearches.Enqueue(searchQuery);
                return this.searchAnswers.TryDequeue(out var searchAnswer)
                    ? new HttpResponseMessage(searchAnswer.Status) { Content = new StringContent(searchAnswer.Body, Encoding.UTF8, "application/json") }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);

            case "/spreadsheet/formulas/compute":
                this.computedTables.Enqueue(await request.Content!.ReadAsStringAsync(cancellationToken));
                return this.ComputedFormulas is { } computedFormulas ? Answer(computedFormulas, "application/json") : new HttpResponseMessage(HttpStatusCode.NotFound);

            case "/mathematics/linear-algebra":
                this.computedMatrices.Enqueue(await request.Content!.ReadAsStringAsync(cancellationToken));
                return this.ComputedMatrix is { } computedMatrix ? Answer(computedMatrix, "application/json") : new HttpResponseMessage(HttpStatusCode.NotFound);

            case "/open/path":
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                {
                    this.shownPaths.Enqueue(body.RootElement.GetProperty("path").GetString() ?? string.Empty);
                    return new HttpResponseMessage(this.FileManagerStatus) { Content = new StringContent(this.FileManagerAnswer, Encoding.UTF8, "application/json") };
                }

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

                    var withParts = body.RootElement.GetProperty("with_parts").GetBoolean();
                    return Answer(JsonSerializer.Serialize(new { results = texts.Select(text => withParts ? this.ToResponseWithParts(text) : ToResponse(this.Filter(text))) }), "application/json");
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
    /// CharacterBudget in runtime/src/file_data/budget.rs. Pages, see PageBreak, go and count the same way.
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
    /// The events the runtime sends for a part of a file, see RustService.ReadFilePartAsync: the facts about the file, the
    /// lines or pages of the part, what the filter removed, and the end of the part.
    /// </summary>
    /// <remarks>
    /// Like the runtime, it filters each unit whole before it leaves out the characters the app received already, sends
    /// the first line along when asked, stops at the character limit inside a unit and names that unit as the one to go
    /// on at, and answers a part behind the end of the file with RANGE_OUT_OF_BOUNDS. It counts the characters of the
    /// content only, not the line breaks the app adds, and sends no empty unit.
    /// </remarks>
    private string StreamPart(string streamId, string content, NameValueCollection query)
    {
        var units = this.PageBreak is { } pageBreak ? content.Split(pageBreak) : LinesOf(content);
        var from = NumberOf(query["from"]) ?? 1;
        var to = Math.Min(NumberOf(query["to"]) ?? units.Length, units.Length);
        var skip = NumberOf(query["skip_characters"]) ?? 0;
        var limit = this.IgnoresCharacterLimit ? int.MaxValue : NumberOf(query["max_characters"]) ?? int.MaxValue;
        var events = new StringBuilder();
        var findings = new List<object>();
        var spent = 0;
        int? resumeUnit = null;

        AppendEvent(string.Empty, new { Facts = new { format = this.PageBreak is null ? "text" : "onenote", unit = this.PageBreak is null ? "line" : "page", unit_count = this.PageBreak is null ? (int?)null : units.Length, sheet_names = (string[]?)null } });
        foreach (var error in this.ErrorsOfPart)
            AppendEvent(string.Empty, new { Error = JsonNode.Parse(error) });

        if (from > units.Length)
        {
            AppendEvent(string.Empty, new { Error = new { code = "RANGE_OUT_OF_BOUNDS", message = "The part starts behind the end of the file.", page_number = (int?)null, detected_format = (string?)null } });
            AppendEvent(string.Empty, new { PartEnd = new { is_complete = true, resume_unit = (int?)null, resume_sheet = (string?)null, more_follows = false, last_unit = (int?)units.Length } });
            return events.ToString();
        }

        if (query["with_first_line"] == "true" && from > 1)
        {
            var firstLine = this.Filter(units[0]);
            findings.AddRange(firstLine.Findings);
            SendUnit(1, firstLine.Text);
        }

        for (var number = from; number <= to && resumeUnit is null; number++)
        {
            var filtered = this.Filter(units[number - 1]);
            findings.AddRange(filtered.Findings);
            SendUnit(number, number == from ? filtered.Text[Math.Min(skip, filtered.Text.Length)..] : filtered.Text);
        }

        if (findings.Count > 0)
            AppendEvent(string.Empty, new { PromptInjection = new { findings, redacted_count = findings.Count } });

        var readToTheEnd = resumeUnit is null && to == units.Length;
        AppendEvent(string.Empty, new { PartEnd = new { is_complete = resumeUnit is null, resume_unit = resumeUnit, resume_sheet = (string?)null, more_follows = resumeUnit is not null || to < units.Length, last_unit = this.PageBreak is not null || readToTheEnd ? units.Length : (int?)null } });
        return events.ToString();

        void SendUnit(int number, string text)
        {
            var room = Math.Max(limit - spent, 0);
            var sent = text.Length > room ? text[..room] : text;
            if (sent.Length > 0)
                AppendEvent(sent, this.MetadataOf(number));

            spent += sent.Length;
            if (sent.Length < text.Length)
                resumeUnit = number;
        }

        void AppendEvent(string eventContent, object metadata) => events.Append("data: ").Append(JsonSerializer.Serialize(new { content = eventContent, stream_id = streamId, metadata })).Append("\n\n");
    }

    /// <summary>
    /// The events the runtime sends for a part of a workbook, see SheetHeading: the facts with the names of the sheets,
    /// the rows of the part, what the filter removed, and the end of the part.
    /// </summary>
    /// <remarks>
    /// Like the runtime, it reads every sheet in order without a sheet, refuses a range of rows without a sheet when the
    /// workbook has several, finds a sheet by its name in either Unicode normalization, and sends the first row of the
    /// sheet along when asked. It stops at the character limit as StreamPart does, and a part which stops right at the
    /// end of a sheet goes on at the first row of the next one, which its end names.
    /// </remarks>
    private string StreamWorkbookPart(string streamId, IReadOnlyList<FakeSheet> sheets, NameValueCollection query)
    {
        var from = NumberOf(query["from"]);
        var to = NumberOf(query["to"]);
        var skip = NumberOf(query["skip_characters"]) ?? 0;
        var limit = this.IgnoresCharacterLimit ? int.MaxValue : NumberOf(query["max_characters"]) ?? int.MaxValue;
        var events = new StringBuilder();
        var findings = new List<object>();
        var spent = 0;
        int? resumeUnit = null;
        string? resumeSheet = null;

        var names = sheets.Select(sheet => this.Filter(sheet.Name)).ToList();
        findings.AddRange(names.SelectMany(name => name.Findings));
        AppendEvent(string.Empty, new { Facts = new { format = "xlsx", unit = "row", unit_count = (int?)null, sheet_names = names.Select(name => name.Text).ToArray() } });

        var chosen = Enumerable.Range(0, sheets.Count).ToList();
        if (query["sheet"] is { } sheetName)
        {
            chosen = [..chosen.Where(index => names[index].Text.Normalize() == sheetName.Normalize()).Take(1)];
            if (chosen.Count == 0)
                return Refuse("SHEET_NOT_FOUND", $"The workbook has no sheet '{sheetName}'. Its sheets are: {string.Join(", ", names.Select(name => $"'{name.Text}'"))}.");
        }
        else if ((from is not null || to is not null) && sheets.Count > 1)
            return Refuse("INVALID_REQUEST", $"The workbook has {sheets.Count} sheets, so a range of rows needs the name of a sheet.");

        if (chosen.Count == 1 && from > sheets[chosen[0]].Rows.Length)
        {
            AppendEvent(string.Empty, new { Error = new { code = "RANGE_OUT_OF_BOUNDS", message = $"The part starts at {from}, behind the end of the file.", page_number = (int?)null, detected_format = (string?)null } });
            AppendEvent(string.Empty, new { PartEnd = new { is_complete = true, resume_unit = (int?)null, resume_sheet = (string?)null, more_follows = false, last_unit = (int?)sheets[chosen[0]].Rows.Length } });
            return events.ToString();
        }

        var lastRead = chosen[^1];
        foreach (var index in chosen)
        {
            var rows = sheets[index].Rows;
            var first = from ?? 1;
            var last = Math.Min(to ?? rows.Length, rows.Length);
            if (query["with_first_line"] == "true" && first > 1)
            {
                var head = this.Filter(rows[0]);
                findings.AddRange(head.Findings);
                SendRow(index, 1, head.Text);
            }

            for (var number = first; number <= last && resumeUnit is null; number++)
            {
                var filtered = this.Filter(rows[number - 1]);
                findings.AddRange(filtered.Findings);
                SendRow(index, number, index == chosen[0] && number == first ? filtered.Text[Math.Min(skip, filtered.Text.Length)..] : filtered.Text);
            }

            if (resumeUnit is not null)
                break;
        }

        if (findings.Count > 0)
            AppendEvent(string.Empty, new { PromptInjection = new { findings, redacted_count = findings.Count } });

        if (query["with_formulas"] == "true" && this.FormulasOfPart is { } formulas)
            AppendEvent(string.Empty, new { Formulas = JsonNode.Parse(formulas) });

        var rowsOfLastRead = sheets[lastRead].Rows.Length;
        var readToTheEnd = resumeUnit is null && (to is null || to >= rowsOfLastRead);
        AppendEvent(string.Empty, new { PartEnd = new { is_complete = resumeUnit is null, resume_unit = resumeUnit, resume_sheet = resumeSheet, more_follows = !readToTheEnd, last_unit = readToTheEnd ? rowsOfLastRead : (int?)null } });
        return events.ToString();

        void SendRow(int sheetIndex, int number, string text)
        {
            var room = Math.Max(limit - spent, 0);
            var sent = text.Length > room ? text[..room] : text;
            if (sent.Length > 0)
                AppendEvent(sent, new { Spreadsheet = new { sheet_name = names[sheetIndex].Text, row_number = number } });

            spent += sent.Length;
            if (sent.Length >= text.Length)
                return;

            resumeUnit = number;
            resumeSheet = names[sheetIndex].Text;
        }

        string Refuse(string code, string message)
        {
            AppendEvent(string.Empty, new { Error = new { code, message, page_number = (int?)null, detected_format = (string?)null } });
            AppendEvent(string.Empty, new { PartEnd = new { is_complete = true, resume_unit = (int?)null, resume_sheet = (string?)null, more_follows = false, last_unit = (int?)null } });
            return events.ToString();
        }

        void AppendEvent(string eventContent, object metadata) => events.Append("data: ").Append(JsonSerializer.Serialize(new { content = eventContent, stream_id = streamId, metadata })).Append("\n\n");
    }

    /// <summary>
    /// The sheets of a workbook written as text, see SheetHeading.
    /// </summary>
    private static List<FakeSheet> SheetsOf(string content, string sheetHeading)
    {
        var sheets = new List<FakeSheet>();
        var rows = new List<string>();
        string? name = null;
        foreach (var line in LinesOf(content))
        {
            if (!line.StartsWith(sheetHeading, StringComparison.Ordinal))
            {
                rows.Add(line);
                continue;
            }

            if (name is not null)
                sheets.Add(new FakeSheet(name, [..rows]));

            name = line[sheetHeading.Length..];
            rows.Clear();
        }

        if (name is not null)
            sheets.Add(new FakeSheet(name, [..rows]));

        return sheets;
    }

    /// <summary>
    /// The outline the runtime sends for a Markdown file: its headings, each with its line, as the filter left them.
    /// </summary>
    private string OutlineOf(string content, NameValueCollection query)
    {
        var skip = NumberOf(query["skip_entries"]) ?? 0;
        var max = NumberOf(query["max_entries"]) ?? 200;
        var lines = LinesOf(content);
        var entries = new List<object>();
        var findings = new List<object>();
        var offered = 0;
        var hasMore = false;
        for (var index = 0; index < lines.Length; index++)
        {
            var level = lines[index].TakeWhile(character => character == '#').Count();
            if (level is 0 or > 6)
                continue;

            if (offered++ < skip)
                continue;

            if (entries.Count >= max)
            {
                hasMore = true;
                break;
            }

            var title = this.Filter(lines[index][level..].Trim());
            findings.AddRange(title.Findings);
            entries.Add(new { title = title.Text, level, first_unit = index + 1 });
        }

        return JsonSerializer.Serialize(new { format = "text", unit = "line", entries, has_more = hasMore, findings, redacted_count = findings.Count });
    }

    private static int? NumberOf(string? value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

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
        var findings = Enumerable.Repeat<object>(new { rule_id = "instruction_override", category = "override", before = "", removed = suspiciousPassage, after = "" }, occurrences).ToArray();
        return new(text.Replace(suspiciousPassage, REDACTION_MARKER, StringComparison.Ordinal), findings);
    }

    /// <summary>
    /// Counts the tokens of a text the way the tokenizer of FakeRuntime does.
    /// </summary>
    public static int CountTokens(string text) => (text.Length + CHARACTERS_PER_TOKEN - 1) / CHARACTERS_PER_TOKEN;

    private static object ToResponse(FilteredText filtered) => new { sanitized_text = filtered.Text, findings = filtered.Findings, redacted_count = filtered.Findings.Length };

    /// <summary>
    /// Answers with the text in parts as well, as the runtime takes it apart at each removed passage.
    /// </summary>
    private object ToResponseWithParts(string text)
    {
        var filtered = this.Filter(text);
        var parts = new List<FilteredPart>();
        foreach (var words in text.Split(suspiciousPassage))
        {
            if (parts.Count > 0)
                parts.Add(new("suspicious", suspiciousPassage));

            parts.Add(new("kept", words));
        }

        var sentParts = parts
            .Where(part => part.Text.Length > 0)
            .Skip(this.LosesFirstPart ? 1 : 0)
            .Select(part => new { kind = part.Kind, text = part.Text });

        return new { sanitized_text = filtered.Text, findings = filtered.Findings, redacted_count = filtered.Findings.Length, parts = sentParts };
    }

    private static HttpResponseMessage Answer(string body, string mediaType) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    /// <summary>
    /// A text after the filter, with one finding per removed passage in the wire format of the runtime.
    /// </summary>
    private sealed record FilteredText(string Text, object[] Findings);

    /// <summary>
    /// A part of a text the filter took apart, with its kind as the runtime spells it.
    /// </summary>
    private sealed record FilteredPart(string Kind, string Text);

    /// <summary>
    /// A sheet of a workbook written as text, see SheetHeading.
    /// </summary>
    private sealed record FakeSheet(string Name, string[] Rows);

    /// <summary>
    /// An answer a test prepared, see AnswerNextSearch.
    /// </summary>
    private sealed record PreparedAnswer(HttpStatusCode Status, string Body);
}