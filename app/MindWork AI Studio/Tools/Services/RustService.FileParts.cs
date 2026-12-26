using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.Services;

public sealed partial class RustService
{
    /// <summary>
    /// The most sheets whose formulas are counted at once, which is the most entries the runtime sends of an outline, see
    /// MAX_OUTLINE_ENTRIES in runtime/src/file_data/outline.rs.
    /// </summary>
    private const int MAX_COUNTED_SHEETS = 1_000;

    /// <summary>
    /// Reads a part of a file through the runtime, such as the pages 10 to 12 of a PDF or the rows of one sheet, together
    /// with what the runtime knows about the file and where the part goes on.
    /// </summary>
    /// <remarks>
    /// The runtime filters prompt injections while it reads, and it looks across the edges of the part as it does. It stops
    /// once it sent <paramref name="maxCharacters"/>, so that no more than one part of a file is ever held in memory, and
    /// the part then names where it goes on, see FilePart.RestOfPart. What the filter removed is reported here, for the
    /// action of <paramref name="reportingScope"/>, as soon as the part arrived whole.
    /// </remarks>
    /// <param name="path">The full path of the file.</param>
    /// <param name="request">The part to read.</param>
    /// <param name="maxCharacters">How many characters of content the part holds at most; its formulas count against them as well.</param>
    /// <param name="reportingScope">The action the part is read for, or null when it is read for none.</param>
    /// <param name="reportAs">The source to name to the user when the filter removed something, e.g., the recording whose transcript is read; by default, the file itself.</param>
    /// <param name="token">Cancels reading once nobody needs the part anymore.</param>
    /// <returns>The part, or why it could not be read.</returns>
    public async Task<FilePart> ReadFilePartAsync(string path, FilePartRequest request, int maxCharacters, PromptInjectionReportingScope? reportingScope, PromptInjectionSource? reportAs = null, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharacters);
        ArgumentOutOfRangeException.ThrowIfNegative(request.SkipCharacters, nameof(request));
        if (request.From is < 1 || request.To is < 1 || request.From > request.To)
            throw new ArgumentOutOfRangeException(nameof(request), $"A part runs from unit 1 on and ends behind its start, not from {request.From} to {request.To}.");

        var requestUri = PartRequestUriOf(path, request, maxCharacters);
        using var timeoutTokenSource = new CancellationTokenSource(EXTRACTION_TIMEOUT);
        using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(timeoutTokenSource.Token, token);
        var cancellationToken = cancellationTokenSource.Token;

        FileFacts? facts = null;
        FilePartEnd? end = null;
        FileFormulas? formulas = null;
        var segments = new List<FilePartSegment>();
        var characterCount = 0;
        var failedPages = new List<int>();
        var promptInjectionFindings = new List<PromptInjectionFinding>();
        var promptInjectionRedactedCount = 0;
        var failureCode = FileExtractionErrorCode.NONE;
        string? failureMessage = null;
        string? detectedFormat = null;

        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, requestUri);
            using var response = await this.extractionHttp.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
                this.logger?.LogError(
                    "Failed to read a part of a file from the Rust runtime. Status: {StatusCode}, reason: '{ReasonPhrase}', path: '{Path}', body: '{Body}'",
                    response.StatusCode,
                    response.ReasonPhrase,
                    path,
                    responseBody);

                return FilePart.Failed(FileExtractionErrorCode.REQUEST_FAILED, $"The runtime answered with the status {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new StreamReader(stream);

            // We read line by line instead of checking EndOfStream, which blocks on a network stream and cannot be cancelled:
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (!line.StartsWith("data:", StringComparison.InvariantCulture))
                    continue;

                var jsonContent = line[5..];
                ContentStreamSseEvent? sseEvent;
                try
                {
                    sseEvent = JsonSerializer.Deserialize<ContentStreamSseEvent>(jsonContent, CONTENT_STREAM_JSON_OPTIONS);
                }
                catch (JsonException e)
                {
                    // The runtime may report a failure as a bare JSON string instead of an event:
                    if (!this.TryLogSseErrorMessage(jsonContent, path))
                        this.logger?.LogError(e, "Failed to deserialize an event of a part of '{Path}': {JsonContent}", path, jsonContent);

                    Fail(FileExtractionErrorCode.INVALID_RESPONSE, "The runtime sent a response the app was not able to read.");
                    continue;
                }

                switch (sseEvent?.Metadata)
                {
                    case ContentStreamFactsMetadata { Facts: { } sentFacts }:
                        facts = new(sentFacts.Format ?? string.Empty, FileReadUnit.FromRuntimeName(sentFacts.Unit), sentFacts.UnitCount, sentFacts.SheetNames ?? []);
                        break;

                    case ContentStreamFormulasMetadata { Formulas: { } sentFormulas }:
                        formulas = sentFormulas;
                        break;

                    case ContentStreamPartEndMetadata { PartEnd: { } sentEnd }:
                        end = new(sentEnd.IsComplete, sentEnd.ResumeUnit, sentEnd.ResumeSheet, sentEnd.MoreFollows, sentEnd.LastUnit);
                        break;

                    case ContentStreamErrorMetadata { Error: { } error }:
                        //
                        // A notice tells something about the file, e.g. that its content contradicts its extension,
                        // while the part itself was read. A partial failure costs a single page and keeps the rest of
                        // the part usable. Any other failure means that what arrived is not the part the caller asked
                        // for, so none of it may be passed on as content:
                        //
                        if (error.IsNotice)
                        {
                            this.logger?.LogInformation("The runtime reported a notice while reading a part of '{Path}': code={ErrorCode}, detectedFormat='{DetectedFormat}', message='{Message}'", path, error.ParsedCode, error.DetectedFormat, error.Message);
                            detectedFormat ??= error.DetectedFormat;
                        }
                        else if (error.IsPartialFailure)
                        {
                            if (error.PageNumber is { } pageNumber)
                                failedPages.Add(pageNumber);
                        }
                        else
                        {
                            this.logger?.LogWarning("The runtime reported a failure while reading a part of '{Path}': code={ErrorCode}, detectedFormat='{DetectedFormat}', message='{Message}'", path, error.ParsedCode, error.DetectedFormat, error.Message);
                            Fail(error.ParsedCode, error.Message);
                            detectedFormat ??= error.DetectedFormat;
                        }

                        break;

                    case ContentStreamPromptInjectionMetadata { PromptInjection: { } promptInjection }:
                        promptInjectionRedactedCount += promptInjection.RedactedCount;
                        promptInjectionFindings.AddRange(promptInjection.Findings ?? []);
                        break;

                    //
                    // The runtime sends no images for a part, since the app asks for none. Should one arrive all the
                    // same, it is no text the AI could read:
                    //
                    case ContentStreamImageMetadata:
                    case ContentStreamDocumentMetadata { Document.Image: not null }:
                    case ContentStreamPresentationMetadata { Presentation.Image: not null }:
                        break;

                    default:
                        if (sseEvent?.Content is { Length: > 0 } content)
                            AddSegment(SegmentOf(content, sseEvent.Metadata));

                        break;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            this.logger?.LogInformation("Reading a part of the file '{Path}' was cancelled by the caller.", path);
            return FilePart.Failed(FileExtractionErrorCode.CANCELLED, "The caller cancelled reading the part of the file.");
        }
        catch (OperationCanceledException) when (timeoutTokenSource.IsCancellationRequested)
        {
            this.logger?.LogError("Reading a part of the file '{Path}' timed out after {Timeout}.", path, EXTRACTION_TIMEOUT);
            return FilePart.Failed(FileExtractionErrorCode.TIMEOUT, $"Reading the part of the file timed out after {EXTRACTION_TIMEOUT.TotalMinutes:0} minutes.");
        }
        catch (Exception e)
        {
            this.logger?.LogError(e, "Error reading a part of the file '{Path}'.", path);
            return FilePart.Failed(FileExtractionErrorCode.INTERNAL, e.Message);
        }

        // One line for all pages of the part which could not be read, not one per page:
        if (failedPages.Count > 0)
            this.logger?.LogWarning("The runtime could not read the pages {FailedPages} of a part of '{Path}'.", string.Join(", ", failedPages), path);

        //
        // The runtime answers a part with its facts and its end, and it keeps to the limit. A part with more content than
        // asked for, or without them, would let the caller pass on more than fits, or continue at the wrong place:
        //
        if (failureCode is FileExtractionErrorCode.NONE && characterCount > maxCharacters)
        {
            this.logger?.LogError("The runtime sent {CharacterCount} characters of a part of '{Path}', more than the {MaxCharacters} the app asked for.", characterCount, path, maxCharacters);
            Fail(FileExtractionErrorCode.INVALID_RESPONSE, "The runtime sent more content than the app asked for.");
        }

        if (failureCode is FileExtractionErrorCode.NONE && (facts is null || end is null))
        {
            this.logger?.LogError("The runtime ended a part of '{Path}' without the facts about the file or the end of the part.", path);
            Fail(FileExtractionErrorCode.INVALID_RESPONSE, "The runtime ended the part without the facts about the file or the end of the part.");
        }

        if (failureCode is not FileExtractionErrorCode.NONE || facts is null || end is null)
            return FilePart.Failed(failureCode, failureMessage) with { Facts = facts, End = end, DetectedFormat = detectedFormat };

        //
        // Reported from here rather than from the callers, as in ReadArbitraryFileData: every way of reading a part passes
        // through this method, so no caller can forget it.
        //
        if (promptInjectionRedactedCount > 0)
        {
            var guardService = Program.SERVICE_PROVIDER.GetRequiredService<PromptInjectionGuardService>();
            await guardService.ReportAsync(new(reportAs ?? PromptInjectionSource.FileContent(path), promptInjectionFindings, promptInjectionRedactedCount), reportingScope);
        }

        return new FilePart
        {
            Facts = facts,
            Segments = segments,
            Formulas = formulas,
            End = end,
            RestOfPart = RestOfPart(request, facts, end, segments),
            DetectedFormat = detectedFormat,
            FailedPages = failedPages,
            PromptInjectionFindings = promptInjectionFindings,
            PromptInjectionRedactedCount = promptInjectionRedactedCount
        };

        void Fail(FileExtractionErrorCode code, string? message)
        {
            if (failureCode is not FileExtractionErrorCode.NONE)
                return;

            failureCode = code;
            failureMessage = message;
        }

        //
        // The runtime sends a long line in several pieces, all with the number of that line, and a unit may arrive in
        // pieces for other reasons as well. The pieces of a unit make one segment, without anything in between:
        //
        void AddSegment(FilePartSegment segment)
        {
            characterCount += segment.Content.Length;
            if (segments.Count > 0 && segments[^1] is var last && last.Unit == segment.Unit && last.SheetName == segment.SheetName)
                segments[^1] = last with { Content = last.Content + segment.Content };
            else
                segments.Add(segment);
        }
    }

    /// <summary>
    /// Reads the outline of a file through the runtime: what the file holds, and what stands where, such as the bookmarks
    /// of a PDF, the headings of a Markdown file, or the sheets of a workbook.
    /// </summary>
    /// <remarks>
    /// The titles of the entries passed the prompt injection filter of the runtime. What it removed is reported here, for
    /// the action of <paramref name="reportingScope"/>.
    /// </remarks>
    /// <param name="path">The full path of the file.</param>
    /// <param name="skipEntries">How many entries of the outline to pass over, for the next page of a long outline.</param>
    /// <param name="maxEntries">How many entries to read at most.</param>
    /// <param name="reportingScope">The action the outline is read for, or null when it is read for none.</param>
    /// <param name="reportAs">The source to name to the user when the filter removed something, e.g., the recording whose transcript is read; by default, the file itself.</param>
    /// <param name="token">Cancels reading once nobody needs the outline anymore.</param>
    /// <returns>The outline, or why the runtime made none.</returns>
    public async Task<FileOutline> ReadFileOutlineAsync(string path, int skipEntries, int maxEntries, PromptInjectionReportingScope? reportingScope, PromptInjectionSource? reportAs = null, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skipEntries);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntries);

        var result = await this.RequestOutlineAsync(path, $"/retrieval/fs/outline?path={Uri.EscapeDataString(path)}&skip_entries={skipEntries.ToString(CultureInfo.InvariantCulture)}&max_entries={maxEntries.ToString(CultureInfo.InvariantCulture)}", token);
        if (result.Outline is { RedactedCount: > 0 } outline)
        {
            var guardService = Program.SERVICE_PROVIDER.GetRequiredService<PromptInjectionGuardService>();
            await guardService.ReportAsync(new(reportAs ?? PromptInjectionSource.FileContent(path), outline.Findings, outline.RedactedCount), reportingScope);
        }

        return result;
    }

    /// <summary>
    /// Counts the sheets and the formulas of a workbook, for a user who is about to lose them.
    /// </summary>
    /// <remarks>
    /// The runtime looks through every sheet, which takes a while for a large workbook. The counts are all the caller gets,
    /// so no name of a sheet reaches a model, and what the prompt injection filter found in the names is not reported.
    /// </remarks>
    /// <param name="path">The full path of the workbook.</param>
    /// <param name="token">Cancels counting once nobody needs the numbers anymore.</param>
    /// <returns>The numbers, or null when the workbook could not be read or holds more sheets than the runtime lists.</returns>
    public async Task<WorkbookContent?> CountWorkbookContentAsync(string path, CancellationToken token = default)
    {
        var result = await this.RequestOutlineAsync(path, $"/retrieval/fs/outline?path={Uri.EscapeDataString(path)}&max_entries={MAX_COUNTED_SHEETS.ToString(CultureInfo.InvariantCulture)}&with_formula_counts=true", token);
        if (result.Outline is not { HasMore: false, ParsedUnit: FileReadUnit.ROW } outline)
            return null;

        return new(outline.Entries.Count, outline.Entries.All(sheet => sheet.FormulaCount is not null) ? outline.Entries.Sum(sheet => sheet.FormulaCount) : null);
    }

    /// <summary>
    /// Asks the runtime for the outline of a file.
    /// </summary>
    /// <param name="path">The full path of the file, for the log.</param>
    /// <param name="requestUri">The request.</param>
    /// <param name="token">Cancels reading once nobody needs the outline anymore.</param>
    /// <returns>The outline, whose findings nobody reported yet, or why the runtime made none.</returns>
    private async Task<FileOutline> RequestOutlineAsync(string path, string requestUri, CancellationToken token)
    {
        //
        // An outline may take a while, e.g. for the sheets of a large workbook, which the runtime looks through cell by
        // cell. Our own timeout bounds it, and the caller's token ends it once nobody needs it:
        //
        using var timeoutTokenSource = new CancellationTokenSource(EXTRACTION_TIMEOUT);
        using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(timeoutTokenSource.Token, token);
        var cancellationToken = cancellationTokenSource.Token;

        FileOutlineResponse? outline;
        try
        {
            using var response = await this.extractionHttp.GetAsync(requestUri, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            // The runtime answers a file it makes no outline of with the reason, just as it reports one while extracting:
            if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.InternalServerError && TryReadOutlineFailure(body) is { } failure)
            {
                this.logger?.LogWarning("The runtime made no outline of '{Path}': code={ErrorCode}, detectedFormat='{DetectedFormat}', message='{Message}'", path, failure.ParsedCode, failure.DetectedFormat, failure.Message);
                return FileOutline.Failed(failure.ParsedCode, failure.Message, failure.DetectedFormat);
            }

            if (!response.IsSuccessStatusCode)
            {
                this.logger?.LogError("Failed to read the outline of a file from the Rust runtime. Status: {StatusCode}, reason: '{ReasonPhrase}', path: '{Path}', body: '{Body}'", response.StatusCode, response.ReasonPhrase, path, body);
                return FileOutline.Failed(FileExtractionErrorCode.REQUEST_FAILED, $"The runtime answered with the status {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            outline = JsonSerializer.Deserialize<FileOutlineResponse>(body, CONTENT_STREAM_JSON_OPTIONS);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            this.logger?.LogInformation("Reading the outline of the file '{Path}' was cancelled by the caller.", path);
            return FileOutline.Failed(FileExtractionErrorCode.CANCELLED, "The caller cancelled reading the outline of the file.");
        }
        catch (OperationCanceledException) when (timeoutTokenSource.IsCancellationRequested)
        {
            this.logger?.LogError("Reading the outline of the file '{Path}' timed out after {Timeout}.", path, EXTRACTION_TIMEOUT);
            return FileOutline.Failed(FileExtractionErrorCode.TIMEOUT, $"Reading the outline of the file timed out after {EXTRACTION_TIMEOUT.TotalMinutes:0} minutes.");
        }
        catch (JsonException e)
        {
            this.logger?.LogError(e, "Failed to deserialize the outline of the file '{Path}'.", path);
            return FileOutline.Failed(FileExtractionErrorCode.INVALID_RESPONSE, "The runtime sent an outline the app was not able to read.");
        }
        catch (Exception e)
        {
            this.logger?.LogError(e, "Error reading the outline of the file '{Path}'.", path);
            return FileOutline.Failed(FileExtractionErrorCode.INTERNAL, e.Message);
        }

        return outline is null
            ? FileOutline.Failed(FileExtractionErrorCode.INVALID_RESPONSE, "The runtime sent an empty outline.")
            : new(outline, FileExtractionErrorCode.NONE, null, null);
    }

    /// <summary>
    /// Searches a file for phrases through the runtime, which answers with the hits, each with the text around it, and
    /// with where a search goes on.
    /// </summary>
    /// <remarks>
    /// The runtime reads the file with the readers of ReadFilePartAsync and compares the phrases with the text as the file
    /// holds it, before its prompt injection filter: a search of a large file takes about as long as reading it. Only the
    /// excerpts of the hits leave the runtime, and each of them passed the filter first, together with the text around it.
    /// What the filter removed is reported here, for the action of <paramref name="reportingScope"/>.<br/><br/>
    /// The runtime stops after one hit more than <paramref name="maxHits"/>, at the end of the part, or once
    /// <paramref name="searchTime"/> is over, and it holds that time itself. Our own timeout only ends a request which
    /// the runtime never answers, e.g., because a reader hangs before the first text of the file.
    /// </remarks>
    /// <param name="path">The full path of the file.</param>
    /// <param name="phrases">The phrases to find, see SearchInFileTool.ReadRequest.</param>
    /// <param name="part">The part of the file to search. The first line never comes along: a search shows no content.</param>
    /// <param name="maxHits">How many hits the caller keeps at most.</param>
    /// <param name="searchTime">How long the runtime searches before it answers with the hits it found so far.</param>
    /// <param name="reportingScope">The action the search runs for, or null when it runs for none.</param>
    /// <param name="reportAs">The source to name to the user when the filter removed something, e.g., the recording whose transcript is read; by default, the file itself.</param>
    /// <param name="token">Cancels the search once nobody needs it.</param>
    /// <returns>What the search found, or why the runtime did not search the file.</returns>
    public async Task<FileTextSearch> SearchFileAsync(string path, IReadOnlyList<string> phrases, FilePartRequest part, int maxHits, TimeSpan searchTime, PromptInjectionReportingScope? reportingScope, PromptInjectionSource? reportAs = null, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(phrases.Count, nameof(phrases));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxHits);
        ArgumentOutOfRangeException.ThrowIfNegative(part.SkipCharacters, nameof(part));
        if (part.From is < 1 || part.To is < 1 || part.From > part.To)
            throw new ArgumentOutOfRangeException(nameof(part), $"A part runs from unit 1 on and ends behind its start, not from {part.From} to {part.To}.");

        var requestUri = SearchRequestUriOf(path, phrases, part, maxHits, searchTime);
        using var timeoutTokenSource = new CancellationTokenSource(EXTRACTION_TIMEOUT);
        using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(timeoutTokenSource.Token, token);
        var cancellationToken = cancellationTokenSource.Token;

        FileTextSearchResponse? search;
        try
        {
            using var response = await this.extractionHttp.GetAsync(requestUri, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            // The runtime answers a file it does not search with the reason, just as it reports one while extracting:
            if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.InternalServerError && TryReadSearchFailure(body) is { } failure)
            {
                this.logger?.LogWarning("The runtime did not search '{Path}': code={ErrorCode}, detectedFormat='{DetectedFormat}', message='{Message}'", path, failure.ParsedCode, failure.DetectedFormat, failure.Message);
                return FileTextSearch.Failed(failure.ParsedCode, failure.Message, failure.Unit is null ? null : FileReadUnit.FromRuntimeName(failure.Unit), failure.LastUnit);
            }

            if (!response.IsSuccessStatusCode)
            {
                this.logger?.LogError("Failed to search a file through the Rust runtime. Status: {StatusCode}, reason: '{ReasonPhrase}', path: '{Path}', body: '{Body}'", response.StatusCode, response.ReasonPhrase, path, body);
                return FileTextSearch.Failed(FileExtractionErrorCode.REQUEST_FAILED, $"The runtime answered with the status {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            search = JsonSerializer.Deserialize<FileTextSearchResponse>(body, CONTENT_STREAM_JSON_OPTIONS);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            this.logger?.LogInformation("Searching the file '{Path}' was cancelled by the caller.", path);
            return FileTextSearch.Failed(FileExtractionErrorCode.CANCELLED, "The caller cancelled searching the file.");
        }
        catch (OperationCanceledException) when (timeoutTokenSource.IsCancellationRequested)
        {
            this.logger?.LogError("Searching the file '{Path}' timed out after {Timeout}.", path, EXTRACTION_TIMEOUT);
            return FileTextSearch.Failed(FileExtractionErrorCode.TIMEOUT, $"Searching the file timed out after {EXTRACTION_TIMEOUT.TotalMinutes:0} minutes.");
        }
        catch (JsonException e)
        {
            this.logger?.LogError(e, "Failed to deserialize the search of the file '{Path}'.", path);
            return FileTextSearch.Failed(FileExtractionErrorCode.INVALID_RESPONSE, "The runtime sent a search the app was not able to read.");
        }
        catch (Exception e)
        {
            this.logger?.LogError(e, "Error searching the file '{Path}'.", path);
            return FileTextSearch.Failed(FileExtractionErrorCode.INTERNAL, e.Message);
        }

        if (search is null)
            return FileTextSearch.Failed(FileExtractionErrorCode.INVALID_RESPONSE, "The runtime sent an empty search.");

        if (search.RedactedCount > 0)
        {
            var guardService = Program.SERVICE_PROVIDER.GetRequiredService<PromptInjectionGuardService>();
            await guardService.ReportAsync(new(reportAs ?? PromptInjectionSource.FileContent(path), search.Findings, search.RedactedCount), reportingScope);
        }

        return new(search, FileExtractionErrorCode.NONE, null);
    }

    private static string PartRequestUriOf(string path, FilePartRequest request, int maxCharacters)
    {
        //
        // The stream ID names the stream in the log of the runtime. The app asks for no images: the AI cannot read them
        // as text, and the runtime filters no images for prompt injections.
        //
        var requestUri = new StringBuilder($"/retrieval/fs/extract?path={Uri.EscapeDataString(path)}&stream_id={Guid.NewGuid()}&extract_images=false&include_token_count=false&with_facts=true");
        requestUri.Append(CultureInfo.InvariantCulture, $"&max_characters={maxCharacters}");
        if (request.From is { } from)
            requestUri.Append(CultureInfo.InvariantCulture, $"&from={from}");

        if (request.To is { } to)
            requestUri.Append(CultureInfo.InvariantCulture, $"&to={to}");

        if (request.Sheet is { } sheet)
            requestUri.Append($"&sheet={Uri.EscapeDataString(sheet)}");

        if (request.SkipCharacters > 0)
            requestUri.Append(CultureInfo.InvariantCulture, $"&skip_characters={request.SkipCharacters}");

        if (request.WithFirstLine)
            requestUri.Append("&with_first_line=true");

        if (request.WithFormulas)
            requestUri.Append("&with_formulas=true");

        return requestUri.ToString();
    }

    /// <summary>
    /// The segment of a piece of content, with the unit its metadata names.
    /// </summary>
    private static FilePartSegment SegmentOf(string content, ContentStreamSseMetadata? metadata) => metadata switch
    {
        ContentStreamTextMetadata text => new(content, text.Text?.LineNumber, null),
        ContentStreamPdfMetadata pdf => new(content, pdf.Pdf?.PageNumber, null),
        ContentStreamSpreadsheetMetadata sheet => new(content, sheet.Spreadsheet?.RowNumber, sheet.Spreadsheet?.SheetName),
        ContentStreamDocumentMetadata document => new(content, document.Document?.PageNumber, null),
        ContentStreamPresentationMetadata presentation => new(content, presentation.Presentation?.SlideNumber, null),
        _ => new(content, null, null)
    };

    /// <summary>
    /// The request which reads the rest of a part that stopped at the character limit, or null when the part arrived whole.
    /// </summary>
    /// <remarks>
    /// The rest goes on behind what arrived of the unit where the part stopped, see FilePartRequest.ContinuedAt.
    /// </remarks>
    private static FilePartRequest? RestOfPart(FilePartRequest request, FileFacts facts, FilePartEnd end, IReadOnlyList<FilePartSegment> segments)
    {
        if (end.IsComplete)
            return null;

        // A file without units goes on behind every character which arrived:
        if (!facts.Unit.HasUnits || end.ResumeUnit is not { } resumeUnit)
            return request with { SkipCharacters = request.SkipCharacters + segments.Sum(segment => segment.Content.Length) };

        //
        // A part which stopped inside the first line that came along with it, such as the long head of a wide table,
        // goes on with the part itself. Going on at that line would read the file from its start instead:
        //
        if (resumeUnit < (request.From ?? 1))
            return request with { WithFirstLine = false };

        //
        // A workbook read without a sheet goes on in the sheet the runtime names: each sheet numbers its rows from 1, so
        // the unit alone would not tell where. That is the next sheet when the part stopped right at the end of one. The
        // runtime reads only that sheet then, so the sheets behind it, which the facts name in order, need parts of their
        // own:
        //
        // A request which names its sheet reads only that one, whose name the facts may spell in another normalization:
        var sheet = request.Sheet ?? end.ResumeSheet;
        var receivedOfUnit = segments.Where(segment => segment.Unit == resumeUnit && (request.Sheet is not null || segment.SheetName == sheet)).Sum(segment => segment.Content.Length);
        return request.ContinuedAt(resumeUnit, sheet, receivedOfUnit, facts.SheetNames.FirstOrDefault());
    }

    private static string SearchRequestUriOf(string path, IReadOnlyList<string> phrases, FilePartRequest part, int maxHits, TimeSpan searchTime)
    {
        // The runtime takes the phrases as a JSON array, so that a phrase may hold any character, a comma or a semicolon as well:
        var phrasesJson = new JsonArray([..phrases.Select(phrase => JsonValue.Create(phrase))]).ToJsonString();
        var milliseconds = Math.Max(1L, (long)Math.Ceiling(searchTime.TotalMilliseconds));
        var requestUri = new StringBuilder($"/retrieval/fs/search?path={Uri.EscapeDataString(path)}&phrases={Uri.EscapeDataString(phrasesJson)}");
        requestUri.Append(CultureInfo.InvariantCulture, $"&max_hits={maxHits}&max_milliseconds={milliseconds}");
        if (part.From is { } from)
            requestUri.Append(CultureInfo.InvariantCulture, $"&from={from}");

        if (part.To is { } to)
            requestUri.Append(CultureInfo.InvariantCulture, $"&to={to}");

        if (part.Sheet is { } sheet)
            requestUri.Append($"&sheet={Uri.EscapeDataString(sheet)}");

        if (part.SkipCharacters > 0)
            requestUri.Append(CultureInfo.InvariantCulture, $"&skip_characters={part.SkipCharacters}");

        return requestUri.ToString();
    }

    private static FileTextSearchFailureResponse? TryReadSearchFailure(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<FileTextSearchFailureResponse>(body, CONTENT_STREAM_JSON_OPTIONS);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static FileOutlineFailureResponse? TryReadOutlineFailure(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<FileOutlineFailureResponse>(body, CONTENT_STREAM_JSON_OPTIONS);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}