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
/// How the file is searched, see FilePhraseSearcher, which other tools use as well. The file is named, checked, and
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
    /// What the tool does, before the folders it reaches in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Search a file on the computer of the user for words or phrases, and show where they stand: the line, page, slide, or row of each hit, with the text around it. Finds a phrase regardless of case and of the line breaks between its words, but only within one line, page, slide, or row.";

    private readonly FilePhraseSearcher searcher = new(rustService, contextWindowRoom, logger);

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
                - Pass up to {SearchPhrases.MAX_PHRASES} `phrases`. A hit holds one of them, regardless of case and of the spaces and line breaks between its words, but only within one line, page, slide, or row. The tool knows no word forms and no synonyms, so pass the forms you expect.
                - Each hit names its `line`, `page`, `slide`, or `row`, together with the `sheet` of a row, which `read_file` takes as `from` and `sheet`, and shows the text around it. A hit far inside a long line or page names `skip_characters` as well, and one in a file without lines or pages, such as a web page, names it instead. `read_file` takes it as it is.
                - Pass `from` and `to`, or `sheet`, to search only a part of the file.
                - A call stops after {FilePhraseSearcher.MAX_HITS} hits or after about a minute. When `has_more` is true, the file goes on behind what the call searched, and `next` holds the arguments which search on there. Pass them unchanged, and search on only as far as the request of the user needs it.{webSearchRule}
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
            AllowedComponents = [Components.CHAT, Components.AGENT_MODE]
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
        .RequiredStringArray(PHRASES_ARGUMENT, $"1 to {SearchPhrases.MAX_PHRASES} words or phrases to find, each a single line of at most {SearchPhrases.MAX_PHRASE_CHARACTERS} characters. A hit holds any of them.")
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
        if (room.Tokens < FilePhraseSearcher.LEAST_ROOM_TOKENS)
            throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

        string shownPath;
        FoundPhrases? found;
        await using (var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope))
        {
            shownPath = await FilesToolReading.ShownPathAsync(guardService, request.File, reportingScope);
            found = await this.searcher.SearchAsync(context, readable.ToRead(request.File), request.Phrases, request.Part, room, Describe, reportingScope, token);
        }

        if (found is null)
            throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

        return new ToolExecutionResult
        {
            JsonContent = Describe(found),
            Sources = SourcesOf(shownPath, request.File.FullPath, found.Facts, found.Hits),
            Passages = PassagesOf(shownPath, request.File.FullPath, found.Facts, found.Hits),
            RequiredProviderConfidence = FilesToolReading.RequiredConfidenceOf(readable.DataSources, context),
            RequiredOutboundDataRestriction = FilesToolReading.RequiredOutboundDataOf(readable.DataSources, context)
        };

        JsonObject Describe(FoundPhrases result) => DescribeResult(shownPath, result.Facts, request.Phrases, result.Searched, result.Hits, result.Next, result.Issues);
    }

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
        var phrases = SearchPhrases.Read(arguments);
        var sheet = ToolArgumentReader.ReadOptionalLine(arguments, SHEET_ARGUMENT, FilePartArguments.MAX_SHEET_CHARACTERS, "to search every sheet");
        var from = ToolArgumentReader.ReadOptionalPositiveInt(arguments, FROM_ARGUMENT, "to start at the beginning");
        var to = ToolArgumentReader.ReadOptionalPositiveInt(arguments, TO_ARGUMENT, "to search to the end");
        if (from is { } first && to is { } last && first > last)
            throw new ArgumentException($"Argument '{FROM_ARGUMENT}' must not lie behind argument '{TO_ARGUMENT}', but the search would run from {first} back to {last}.");

        var skipCharacters = ToolArgumentReader.ReadOptionalPositiveInt(arguments, SKIP_CHARACTERS_ARGUMENT, "unless next names it") ?? 0;
        return new SearchInFileRequest(file, phrases, new FilePartRequest(from ?? (to is null ? null : 1), to, sheet, skipCharacters));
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
        var description = new JsonObject { [PATH_ARGUMENT] = shownPath };
        FilePartJson.AddHits(description, new FoundPhrases(facts, searched, hits, next, issues), phrases, new JsonObject { [PATH_ARGUMENT] = shownPath });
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