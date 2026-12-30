using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Searches a file on the computer of the user for words or phrases, and shows where they stand, each hit with the text
/// around it.
/// </summary>
/// <remarks>
/// The runtime searches the file in one pass with the readers of Read File, see RustService.SearchFileAsync. It compares
/// the phrases with the text as the file holds it, before its prompt injection filter, which makes a search about as fast
/// as reading the file, and filters only the excerpts it returns, each together with the text around it. A call stops
/// after a number of hits or after a time, and names in next where the search goes on. So it keeps no state, and unlike a
/// page of hits, which would have to search the file from its start again, the next call goes on where the last one
/// stopped: a large file with few hits would otherwise take minutes for every page. The file is named, checked, and
/// confirmed as for Read File, see FilesToolReading.
/// </remarks>
public sealed class SearchInFileTool(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, RustService rustService, FileTranscriptService transcripts, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger<SearchInFileTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SearchInFileTool).Namespace, nameof(SearchInFileTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(SearchInFileTool).Namespace, nameof(SearchInFileTool));

    private const string PATH_ARGUMENT = FilesToolReading.PATH_ARGUMENT;
    private const string PHRASES_ARGUMENT = FilePartArguments.PHRASES_ARGUMENT;
    private const string SHEET_ARGUMENT = FilePartArguments.SHEET_ARGUMENT;
    private const string FROM_ARGUMENT = FilePartArguments.FROM_ARGUMENT;
    private const string TO_ARGUMENT = FilePartArguments.TO_ARGUMENT;
    private const string SKIP_CHARACTERS_ARGUMENT = FilePartArguments.SKIP_CHARACTERS_ARGUMENT;

    /// <summary>
    /// How many phrases a call searches for at most.
    /// </summary>
    internal const int MAX_PHRASES = 5;

    /// <summary>
    /// How long a phrase may be, in UTF-16 code units. A search finds words or a short passage, not a page. The runtime
    /// holds the same limit, see MAX_PHRASE_CHARACTERS in runtime/src/file_data/phrases.rs.
    /// </summary>
    internal const int MAX_PHRASE_CHARACTERS = 200;

    /// <summary>
    /// How many hits a call returns at most.
    /// </summary>
    internal const int MAX_HITS = 20;

    /// <summary>
    /// The room below which nothing is searched at all: the result could not hold a single hit.
    /// </summary>
    private const int LEAST_ROOM_TOKENS = 300;

    /// <summary>
    /// How often the hits are cut and counted again until the result fits into the room.
    /// </summary>
    private const int MAX_FITTING_ATTEMPTS = 5;

    /// <summary>
    /// The share of the hits which a count lets fit that a cut keeps, leaving room for hits longer than their average.
    /// </summary>
    private const int FITTING_PERCENT = 90;

    /// <summary>
    /// How long a call searches before it answers with the hits it found so far. The runtime holds the time itself.
    /// </summary>
    internal static readonly TimeSpan SEARCH_TIME = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How far behind the start of its line, page, slide, or row a hit may be before the result says how far.
    /// </summary>
    /// <remarks>
    /// A unit can be longer than what Read File returns at once, such as a transcript or a JSON file in a single line. Its
    /// number alone would then lead the model to the start of the unit and not to the hit.
    /// </remarks>
    internal const int FAR_INSIDE_UNIT_CHARACTERS = 1_000;

    /// <summary>
    /// What the tool does, before the folders it reaches in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Search a file on the computer of the user for words or phrases, and show where they stand: the line, page, slide, or row of each hit, with the text around it. Finds a phrase regardless of case and of the line breaks between its words, but only within one line, page, slide, or row.";

    /// <summary>
    /// Words the rules the model follows when it searches files.
    /// </summary>
    /// <remarks>
    /// When a search ends web search for the chat, the model learns so beforehand, see WebSearchFirstRule. The registered
    /// instructions describe the default, which ends web search.
    /// </remarks>
    /// <param name="endsWebSearch">Whether a search takes away a web search which the request offers.</param>
    internal static string BuildSystemPromptInstructions(bool endsWebSearch)
    {
        var webSearchRule = endsWebSearch ? WebSearchFirstRule.Build("Searching inside files makes", "search inside files") : string.Empty;
        return $"""
                Use `search_in_file` to find where a file on the computer of the user mentions something, e.g., a term in a long PDF file or a value in a large CSV file, before you read the parts around the hits with `read_file`.
                - Pass up to {MAX_PHRASES} `phrases`. A hit holds one of them, regardless of case and of the spaces and line breaks between its words, but only within one line, page, slide, or row. The tool knows no word forms and no synonyms, so pass the forms you expect.
                - Each hit names its `line`, `page`, `slide`, or `row`, together with the `sheet` of a row, which `read_file` takes as `from` and `sheet`, and shows the text around it. A hit far inside a long line or page names `skip_characters` as well, and one in a file without lines or pages, such as a web page, names it instead. `read_file` takes it as it is.
                - Pass `from` and `to`, or `sheet`, to search only a part of the file.
                - A call stops after {MAX_HITS} hits or after about a minute. When `has_more` is true, the file goes on behind what the call searched, and `next` holds the arguments which search on there. Pass them unchanged, and search on only as far as the request of the user needs it.{webSearchRule}
                """;
    }

    public string ImplementationKey => ToolSelectionRules.SEARCH_IN_FILE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.SEARCH_IN_FILE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.SEARCH_IN_FILE_TOOL_ID,

        // The user chooses the folders in the chat, and confirms every call there, as for Read File:
        VisibleIn = new ToolVisibilityDefinition
        {
            AllowedComponents = [Components.CHAT]
        },

        // The minimum provider confidence is that of the collection, see FilesToolCollection:
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FilesToolSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),

        // The default restriction ends web search, see ResolveSystemPromptInstructionsAsync:
        SystemPromptInstructions = BuildSystemPromptInstructions(endsWebSearch: true),
        Function = new ToolFunctionDefinition
        {
            Name = ToolSelectionRules.SEARCH_IN_FILE_TOOL_ID,
            DescriptionForLLM = DESCRIPTION,
            Parameters = BuildParameters()
        }
    };

    /// <inheritdoc />
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) => FilesToolReading.ResolveFunctionAsync(toolSettingsService, defaultWriteFolder, definition, context);

    /// <inheritdoc />
    public async ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        BuildSystemPromptInstructions(endsWebSearch: await FilesToolReading.EndsWebSearchAsync(toolSettingsService, definition, context));

    private static JsonElement BuildParameters() => ToolParameterSchemaBuilder.Create()
        .RequiredString(PATH_ARGUMENT, FilesToolReading.PATH_DESCRIPTION)
        .RequiredStringArray(PHRASES_ARGUMENT, $"1 to {MAX_PHRASES} words or phrases to find, each a single line of at most {MAX_PHRASE_CHARACTERS} characters. A hit holds any of them.")
        .OptionalInteger(FROM_ARGUMENT, $"Optional first unit to search, counted from 1: a line, a page, a slide, or a row of the sheet named in {SHEET_ARGUMENT}. Leave it out to start at the beginning.")
        .OptionalInteger(TO_ARGUMENT, $"Optional last unit to search, counted as {FROM_ARGUMENT}. Leave it out to search to the end.")
        .OptionalString(SHEET_ARGUMENT, $"Optional name of a sheet of a workbook to search only that one, as get_file_outline or read_file name it. A workbook with several sheets needs it for {FROM_ARGUMENT} and {TO_ARGUMENT}. Leave it out to search every sheet.")
        .OptionalInteger(SKIP_CHARACTERS_ARGUMENT, "Optional number of characters at the start of the first unit which an earlier call searched already, as next gives it. Leave it out otherwise.")
        .Build();

    public string Icon => AppIcons.SEARCH_IN_FILE;

    // The text of a file comes from anybody who could put the file there, e.g., through a download:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The file is read on this computer, and the arguments go nowhere else:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // Reading the files of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows which file the model searched, and for what, which is what the user confirmed anyway:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Search In File");

    public string GetDescription() => TA("Lets the AI search files on your computer for words and phrases. You confirm every call.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDefaultValue(fieldName);

    public bool IsSettingsFieldVisible(string fieldName, IReadOnlyDictionary<string, string> settingsValues) => FilesToolSettingsFields.IsVisible(fieldName, settingsValues);

    // The warnings concern the settings of all Files tools, which Find Files reports once for the whole collection.

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FilesToolSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    /// <remarks>
    /// Names the file by its full path: the user confirms the call, and the model never sees it.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments, await FilesToolReading.RootsOfAsync(toolSettingsService, defaultWriteFolder, context), FilesToolSettings.ReadExclusions(context.SettingsValues));
        FilesToolReading.CheckReadable(context, request.File);
        return DescribeRequest(request);
    }

    /// <summary>
    /// Says what a call is about to search, for the user who confirms it.
    /// </summary>
    /// <param name="request">The call, as ReadRequest read it.</param>
    internal static ToolCallDescription DescribeRequest(SearchInFileRequest request)
    {
        List<ToolCallSentence> sentences = [new ToolCallSentence(TB("The AI wants to search the file '{0}' for: {1}."), [ToolCallValue.OfPath(request.File.FullPath), ToolCallValue.List(request.Phrases)])];
        var part = request.Part;
        if (part.From is not null || part.To is not null)
        {
            var from = ToolCallValue.Of(part.From ?? 1);
            var to = part.To is { } last ? ToolCallValue.Of(last) : null;
            var isSingle = part.To is { } single && single == (part.From ?? 1);
            sentences.Add((FilesToolReading.UnitOfType(request.File.FullPath), part.Sheet, isSingle, to) switch
            {
                (FileReadUnit.ROW, { } sheet, true, _) => new ToolCallSentence(TB("It searches only row {0} of the sheet '{1}'."), [from, ToolCallValue.Of(sheet)]),
                (FileReadUnit.ROW, { } sheet, false, { } end) => new ToolCallSentence(TB("It searches only rows {0} to {1} of the sheet '{2}'."), [from, end, ToolCallValue.Of(sheet)]),
                (FileReadUnit.ROW, { } sheet, false, null) => new ToolCallSentence(TB("It searches only the sheet '{1}', from row {0} on."), [from, ToolCallValue.Of(sheet)]),
                (FileReadUnit.ROW, null, true, _) => new ToolCallSentence(TB("It searches only row {0}."), [from]),
                (FileReadUnit.ROW, null, false, { } end) => new ToolCallSentence(TB("It searches only rows {0} to {1}."), [from, end]),
                (FileReadUnit.ROW, null, false, null) => new ToolCallSentence(TB("It searches from row {0} on."), [from]),
                (FileReadUnit.PAGE, _, true, _) => new ToolCallSentence(TB("It searches only page {0}."), [from]),
                (FileReadUnit.PAGE, _, false, { } end) => new ToolCallSentence(TB("It searches only pages {0} to {1}."), [from, end]),
                (FileReadUnit.PAGE, _, false, null) => new ToolCallSentence(TB("It searches from page {0} on."), [from]),
                (FileReadUnit.SLIDE, _, true, _) => new ToolCallSentence(TB("It searches only slide {0}."), [from]),
                (FileReadUnit.SLIDE, _, false, { } end) => new ToolCallSentence(TB("It searches only slides {0} to {1}."), [from, end]),
                (FileReadUnit.SLIDE, _, false, null) => new ToolCallSentence(TB("It searches from slide {0} on."), [from]),
                (_, _, true, _) => new ToolCallSentence(TB("It searches only line {0}."), [from]),
                (_, _, false, { } end) => new ToolCallSentence(TB("It searches only lines {0} to {1}."), [from, end]),
                _ => new ToolCallSentence(TB("It searches from line {0} on."), [from])
            });
        }
        else if (part.Sheet is { } wholeSheet)
            sentences.Add(new ToolCallSentence(TB("It searches only the sheet '{0}'."), [ToolCallValue.Of(wholeSheet)]));

        if (part.SkipCharacters > 0)
            sentences.Add(new ToolCallSentence(TB("The AI searched the first {0} characters where the search starts already, so it goes on behind them."), [ToolCallValue.Of(part.SkipCharacters)]));

        FilesToolReading.AddTranscriptNote(sentences, request.File);

        return new ToolCallDescription(sentences);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var roots = await FilesToolReading.RootsOfAsync(toolSettingsService, defaultWriteFolder, context);
        var request = ReadRequest(arguments, roots, FilesToolSettings.ReadExclusions(context.SettingsValues));
        var readable = await FilesToolReading.OpenAsync(transcripts, context, roots, request.File, token);
        var room = await contextWindowRoom.MeasureAsync(context, token);
        if (room.Tokens < LEAST_ROOM_TOKENS)
            throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

        var started = Stopwatch.GetTimestamp();
        string shownPath;
        FileTextSearch search;
        await using (var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope))
        {
            shownPath = await FilesToolReading.ShownPathAsync(guardService, request.File, reportingScope);
            search = await rustService.SearchFileAsync(readable.TextPath, request.Phrases, request.Part, MAX_HITS, SEARCH_TIME, reportingScope, PromptInjectionSource.FileContent(request.File.FullPath), token);
        }

        if (!search.IsSuccess || search.Response is not { } found)
            throw FailureOf(search);

        var facts = new FileFacts(readable.FormatOf(found.Format), found.ParsedUnit, found.UnitCount, found.SheetNames ?? []);
        IReadOnlyList<FilePhraseHit> foundHits = [..found.Hits.Select(hit => new FilePhraseHit(hit.Unit, hit.Sheet, hit.Start, hit.End, hit.Excerpt, hit.PhraseIndexes, hit.ResumeSkipCharacters))];
        IReadOnlyList<FilePartRange> searched = [..found.Searched.Select(range => new FilePartRange(range.Sheet, range.From, range.To))];

        //
        // The first hit beyond those a call returns tells where the next call goes on. The hits which do not fit into the
        // room left in the context window go to the next call as well:
        //
        var keptHits = Math.Min(foundHits.Count, MAX_HITS);
        var next = keptHits < foundHits.Count ? ResumeBefore(foundHits[keptHits], request.Part) : NextOf(found, facts, request.Part);
        var issues = DescribeIssues(facts, found.RanOutOfTime, found.FailedPages, found.DetectedFormat);
        var description = DescribeResult(shownPath, facts, request.Phrases, SearchedOf(searched, foundHits, keptHits), [..foundHits.Take(keptHits)], next, issues);
        if (room.Tokens is { } roomTokens)
        {
            for (var attempt = 0;; attempt++)
            {
                var text = description.ToJsonString();
                var tokens = await contextWindowRoom.CountAsync(context, text, token);

                // Without a count, a token is taken to hold one character, which it does in the text of most files:
                if (tokens <= roomTokens || (tokens is null && text.Length <= roomTokens))
                    break;

                if (keptHits <= 1 || attempt == MAX_FITTING_ATTEMPTS)
                    throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

                var fitting = tokens is { } counted ? keptHits * (long)roomTokens * FITTING_PERCENT / (100L * counted) : keptHits / 2;
                keptHits = (int)Math.Clamp(fitting, 1, keptHits - 1);
                next = ResumeBefore(foundHits[keptHits], request.Part);
                description = DescribeResult(shownPath, facts, request.Phrases, SearchedOf(searched, foundHits, keptHits), [..foundHits.Take(keptHits)], next, issues);
            }
        }

        IReadOnlyList<FilePhraseHit> hits = [..foundHits.Take(keptHits)];
        logger.LogInformation("A file was searched. ToolCallId={ToolCallId}, Format={Format}, Unit={Unit}, PhraseCount={PhraseCount}, HitCount={HitCount}, ElapsedMilliseconds={ElapsedMilliseconds}, RanOutOfTime={RanOutOfTime}, HasMore={HasMore}", context.ToolCallId, facts.Format, facts.Unit, request.Phrases.Count, hits.Count, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, found.RanOutOfTime, next is not null);
        return new ToolExecutionResult
        {
            JsonContent = description,
            Sources = SourcesOf(shownPath, request.File.FullPath, facts, hits),
            Passages = PassagesOf(shownPath, request.File.FullPath, facts, hits),
            RequiredProviderConfidence = FilesToolReading.RequiredConfidenceOf(readable.DataSources, context),
            RequiredOutboundDataRestriction = FilesToolReading.RequiredOutboundDataOf(readable.DataSources, context)
        };
    }

    /// <summary>
    /// The ranges searched, up to where the next call goes on when it starts in front of a hit which this one leaves out.
    /// </summary>
    /// <param name="searched">The ranges the runtime searched.</param>
    /// <param name="hits">The hits it found.</param>
    /// <param name="keptHits">How many of them the call returns.</param>
    private static IReadOnlyList<FilePartRange> SearchedOf(IReadOnlyList<FilePartRange> searched, IReadOnlyList<FilePhraseHit> hits, int keptHits) => keptHits < hits.Count ? SearchedBefore(searched, hits[keptHits]) : searched;

    /// <summary>
    /// The ranges searched in front of a hit, where a search goes on which stops in front of it, see ResumeBefore. The unit
    /// of the hit counts as searched when the search goes on inside it.
    /// </summary>
    /// <param name="searched">The ranges the runtime searched.</param>
    /// <param name="hit">The first hit which the call leaves out.</param>
    internal static IReadOnlyList<FilePartRange> SearchedBefore(IReadOnlyList<FilePartRange> searched, FilePhraseHit hit)
    {
        if (hit.Unit is not { } unit)
            return searched;

        var rangeIndex = searched.ToList().FindLastIndex(range => range.Sheet == hit.Sheet && range.From <= unit && unit <= range.To);
        if (rangeIndex < 0)
            return searched;

        var lastSearched = hit.ResumeSkipCharacters > 0 ? unit : unit - 1;
        var kept = searched.Take(rangeIndex).ToList();
        if (lastSearched >= searched[rangeIndex].From)
            kept.Add(searched[rangeIndex] with { To = lastSearched });

        return kept;
    }

    /// <summary>
    /// The call which goes on in front of a hit, so that it finds that hit again with the text in front of it, but no match
    /// of the hit before.
    /// </summary>
    /// <param name="hit">The first hit which the call leaves out.</param>
    /// <param name="asked">The part of the file the call was asked to search.</param>
    internal static FilePartRequest ResumeBefore(FilePhraseHit hit, FilePartRequest asked) => new(hit.Unit, asked.To, asked.Sheet ?? hit.Sheet, hit.ResumeSkipCharacters);

    /// <summary>
    /// The call which goes on behind a search that returned all its hits, or null when it searched to the end of the file.
    /// </summary>
    /// <remarks>
    /// A search which ran out of time goes on where the runtime stopped. A range or a sheet which the model asked for ends
    /// the call, and the next one searches what follows it, as for Read File: the runtime searches a single sheet when a
    /// call names one.
    /// </remarks>
    /// <param name="found">What the runtime found.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="asked">The part of the file the call was asked to search.</param>
    internal static FilePartRequest? NextOf(FileTextSearchResponse found, FileFacts facts, FilePartRequest asked)
    {
        if (found.Resume is { } resume)
            return new FilePartRequest(resume.From, asked.To, asked.Sheet ?? resume.Sheet, resume.SkipCharacters);

        return asked.To is null && asked.Sheet is null ? null : FilePartReading.FollowingPart(facts, found.MoreFollows, asked);
    }

    /// <summary>
    /// What the model learns when the runtime did not search the file.
    /// </summary>
    private static Exception FailureOf(FileTextSearch search) => search is { FailureCode: FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS, LastUnit: { } lastUnit }
        ? new ArgumentException($"Argument '{FROM_ARGUMENT}' lies behind the end of the file, whose last {FileUnitNames.UnitNameOf(search.Unit)} is {lastUnit}.")
        : FilePartFailures.FailureOf(search.FailureCode, search.FailureMessage);

    /// <summary>
    /// Reads the search the model asked for.
    /// </summary>
    /// <remarks>
    /// A range which names only its end starts at the first unit, as for Read File.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The file, the phrases, and the part to search.</returns>
    /// <exception cref="ArgumentException">An argument is missing or invalid, or the path names no file the tools may read.</exception>
    internal static SearchInFileRequest ReadRequest(JsonElement arguments, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions)
    {
        var file = FilesToolReading.ReadFile(arguments, roots, exclusions);
        var phrases = ToolArgumentReader.ReadRequiredLines(arguments, PHRASES_ARGUMENT, MAX_PHRASES, MAX_PHRASE_CHARACTERS);
        var unsearchable = phrases.FirstOrDefault(phrase => !IsSearchable(phrase));
        if (unsearchable is not null)
            throw new ArgumentException($"The phrase '{unsearchable}' of argument '{PHRASES_ARGUMENT}' holds no character which the tool can search for.");

        var sheet = ToolArgumentReader.ReadOptionalLine(arguments, SHEET_ARGUMENT, FilePartArguments.MAX_SHEET_CHARACTERS, "to search every sheet");
        var from = ToolArgumentReader.ReadOptionalPositiveInt(arguments, FROM_ARGUMENT, "to start at the beginning");
        var to = ToolArgumentReader.ReadOptionalPositiveInt(arguments, TO_ARGUMENT, "to search to the end");
        if (from is { } first && to is { } last && first > last)
            throw new ArgumentException($"Argument '{FROM_ARGUMENT}' must not lie behind argument '{TO_ARGUMENT}', but the search would run from {first} back to {last}.");

        var skipCharacters = ToolArgumentReader.ReadOptionalPositiveInt(arguments, SKIP_CHARACTERS_ARGUMENT, "unless next names it") ?? 0;
        return new SearchInFileRequest(file, phrases, new FilePartRequest(from ?? (to is null ? null : 1), to, sheet, skipCharacters));
    }

    /// <summary>
    /// Whether a phrase holds anything to search for: a character which is neither whitespace nor one which a search passes
    /// over, such as a soft hyphen. A phrase without one would match everywhere without matching anything.
    /// </summary>
    /// <remarks>
    /// The runtime refuses such a phrase as well, see is_searchable in runtime/src/file_data/phrases.rs. The tool checks it
    /// first, so that it can name the phrase and refuse the call before the user confirms it.
    /// </remarks>
    /// <param name="phrase">The phrase as the model passed it.</param>
    internal static bool IsSearchable(string phrase) => phrase.EnumerateRunes().Any(character => !Rune.IsWhiteSpace(character) && !IsPassedOverInSearch(character));

    /// <summary>
    /// Whether a search passes over a character, as a reader does who never sees it, see is_ignored_in_search in
    /// runtime/src/prompt_injection/normalize.rs: the zero-width characters, the controls of the text direction, the soft
    /// hyphen, the combining grapheme joiner, the Arabic letter mark, the Mongolian vowel separator, the variation
    /// selectors, and the tag characters.
    /// </summary>
    private static bool IsPassedOverInSearch(Rune character) => character.Value is >= 0x200B and <= 0x200F or >= 0x2060 and <= 0x2064 or >= 0x2066 and <= 0x2069 or 0xFEFF or 0x00AD or 0x034F or 0x061C or 0x180E or >= 0xFE00 and <= 0xFE0F or >= 0xE0000 and <= 0xE007F;

    /// <summary>
    /// What the model learns about a search besides its hits.
    /// </summary>
    private static IReadOnlyList<string> DescribeIssues(FileFacts facts, bool ranOutOfTime, IReadOnlyCollection<int> failedPages, string? detectedFormat)
    {
        List<string> issues = [];
        if (ranOutOfTime)
            issues.Add("The search stopped before the end of the file to answer in time. next searches on where it stopped.");

        if (failedPages.Count > 0)
            issues.Add($"The pages {string.Join(", ", failedPages)} could not be read, so they were not searched.");

        if (detectedFormat is { Length: > 0 })
            issues.Add($"The content of the file does not match its extension. It was read as {facts.Format}.");

        return issues;
    }

    /// <summary>
    /// Writes the result for the model.
    /// </summary>
    /// <param name="shownPath">The path of the file as the model may read it, after the prompt injection filter.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="phrases">The phrases searched for, as the model passed them.</param>
    /// <param name="searched">The ranges of units searched.</param>
    /// <param name="hits">The hits to return.</param>
    /// <param name="next">The search which goes on behind this one, or null when it reached the end of the file.</param>
    /// <param name="issues">What the model learns about the search besides its hits.</param>
    internal static JsonObject DescribeResult(string shownPath, FileFacts facts, IReadOnlyList<string> phrases, IReadOnlyList<FilePartRange> searched, IReadOnlyList<FilePhraseHit> hits, FilePartRequest? next, IReadOnlyList<string> issues)
    {
        var description = new JsonObject
        {
            [PATH_ARGUMENT] = shownPath,
            ["format"] = facts.Format,
            ["unit"] = FileUnitNames.UnitIdOf(facts.Unit)
        };

        // The number of pages or slides is a fact of the document, and only what its reader knows exactly is told:
        if (facts is { UnitCount: { } pageCount, Unit: FileReadUnit.PAGE })
            description["page_count"] = pageCount;

        if (facts is { UnitCount: { } slideCount, Unit: FileReadUnit.SLIDE })
            description["slide_count"] = slideCount;

        if (facts.SheetNames.Count > 0)
            description["sheets"] = new JsonArray([..facts.SheetNames.Select(sheet => JsonValue.Create(sheet))]);

        if (facts.Unit.HasUnits)
            description["searched"] = new JsonArray([..searched.Select(DescribeRange)]);

        description["hits"] = new JsonArray([..hits.Select(hit => DescribeHit(hit, facts.Unit, phrases))]);
        description["has_more"] = next is not null;
        if (next is not null)
            description["next"] = DescribeNext(shownPath, phrases, next);

        if (issues.Count == 0)
            return description;

        description["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);
        return description;
    }

    private static JsonObject DescribeRange(FilePartRange range)
    {
        var description = new JsonObject();
        if (range.Sheet is { } sheet)
            description[SHEET_ARGUMENT] = sheet;

        description[FROM_ARGUMENT] = range.From;
        description[TO_ARGUMENT] = range.To;
        return description;
    }

    /// <summary>
    /// Writes a hit: where it stands, as Read File takes it, and its excerpt.
    /// </summary>
    private static JsonObject DescribeHit(FilePhraseHit hit, FileReadUnit unit, IReadOnlyList<string> phrases)
    {
        var description = new JsonObject();
        if (hit.Sheet is { } sheet)
            description[SHEET_ARGUMENT] = sheet;

        var isInUnit = unit.HasUnits && hit.Unit is not null;
        if (isInUnit)
            description[FileUnitNames.UnitNameOf(unit)] = hit.Unit;

        if (!isInUnit || hit.Start > FAR_INSIDE_UNIT_CHARACTERS)
            description[SKIP_CHARACTERS_ARGUMENT] = hit.Start;

        description["excerpt"] = hit.Excerpt;

        // With a single phrase, every hit holds that one:
        if (phrases.Count > 1)
            description[PHRASES_ARGUMENT] = new JsonArray([..hit.PhraseIndexes.Select(index => JsonValue.Create(phrases[index]))]);

        return description;
    }

    /// <summary>
    /// Writes the arguments which search on behind this call.
    /// </summary>
    private static JsonObject DescribeNext(string shownPath, IReadOnlyList<string> phrases, FilePartRequest next)
    {
        var description = new JsonObject
        {
            [PATH_ARGUMENT] = shownPath,
            [PHRASES_ARGUMENT] = new JsonArray([..phrases.Select(phrase => JsonValue.Create(phrase))])
        };

        if (next.Sheet is { } sheet)
            description[SHEET_ARGUMENT] = sheet;

        if (next.From is { } from)
            description[FROM_ARGUMENT] = from;

        if (next.To is { } to)
            description[TO_ARGUMENT] = to;

        if (next.SkipCharacters > 0)
            description[SKIP_CHARACTERS_ARGUMENT] = next.SkipCharacters;

        return description;
    }

    /// <summary>
    /// The source of the answer: the file, which a PDF file opens at the page of its first hit, also when the search found
    /// nothing, since that a file does not mention something tells about it as well.
    /// </summary>
    /// <remarks>
    /// The list of sources keeps one entry per file anyway, see SourceExtensions.MergeSources. Where the hits are, the
    /// passages tell, see PassagesOf.
    /// </remarks>
    /// <param name="shownPath">The path of the file as the model read it.</param>
    /// <param name="fullPath">The full path of the file.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="hits">The hits returned.</param>
    internal static IReadOnlyList<Source> SourcesOf(string shownPath, string fullPath, FileFacts facts, IReadOnlyList<FilePhraseHit> hits) =>
        [FilePassages.SourceOf(shownPath, fullPath, facts, hits.FirstOrDefault(hit => hit.Unit is not null)?.Unit)];

    /// <summary>
    /// The passages of the answer: one per hit returned, with its excerpt as the model read it, so that the user can read
    /// every hit below the answer and open the file there.
    /// </summary>
    /// <param name="shownPath">The path of the file as the model read it.</param>
    /// <param name="fullPath">The full path of the file.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="hits">The hits returned, without those left out for the room.</param>
    internal static IReadOnlyList<SourcePassage> PassagesOf(string shownPath, string fullPath, FileFacts facts, IReadOnlyList<FilePhraseHit> hits) =>
        [..hits.Select(hit => FilePassages.PassageOf(shownPath, fullPath, facts, hit.Unit is { } unit ? new FilePartRange(hit.Sheet, unit, unit) : null, hit.Excerpt))];
}