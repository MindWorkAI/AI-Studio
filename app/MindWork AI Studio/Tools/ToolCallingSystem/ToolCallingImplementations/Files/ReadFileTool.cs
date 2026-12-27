using System.Text.Json;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Reads a part of a file on the computer of the user as text, such as the pages 10 to 12 of a PDF file or a range of
/// rows of a sheet.
/// </summary>
/// <remarks>
/// The runtime reads the file with the readers which the chat uses for attached documents, streams it, and filters its
/// text for prompt injections while it reads, also across the edges of the part, see RustService.ReadFilePartAsync. A
/// call reads at most the characters of the setting maxCharactersPerRead and only what fits into the room left in the
/// context window of the model, see ContextWindowRoom, so a large file never lies in memory as a whole. Every result
/// names the arguments which read on where the part ends, so the tool keeps no state between calls.<br/><br/>
/// The file is named by a path as Find Files writes it, with the label of its folder, see FileSearchRoots.TryResolveFile,
/// so the full path, which holds the name of the user on most systems, stays with AI Studio. Reading a file of the user
/// is nothing anybody should allow by a setting alone, so every call asks first, see ApprovalRequirement. The folders and
/// the settings are those of the Files tools, see FilesRoots and FilesToolSettingsFields.
/// </remarks>
public sealed class ReadFileTool(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, RustService rustService, FileTranscriptService transcripts, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger<ReadFileTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ReadFileTool).Namespace, nameof(ReadFileTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ReadFileTool).Namespace, nameof(ReadFileTool));

    private readonly FilePartReading reading = new(rustService, contextWindowRoom, guardService, logger);

    private const string PATH_ARGUMENT = FilesToolReading.PATH_ARGUMENT;
    internal const string SHEET_ARGUMENT = "sheet";
    internal const string FROM_ARGUMENT = "from";
    internal const string TO_ARGUMENT = "to";
    internal const string SKIP_CHARACTERS_ARGUMENT = "skip_characters";

    /// <summary>
    /// How long the name of a sheet may be. A spreadsheet program allows far less, but the facts name a sheet as the
    /// prompt injection filter left it, which may be longer.
    /// </summary>
    private const int MAX_SHEET_CHARACTERS = 500;

    /// <summary>
    /// What the tool does, before the folders it reaches in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Read a part of a file on the computer of the user as text: lines of a text, code, or CSV file, pages of a PDF, Word, or OneNote file, slides of a presentation, or rows of a sheet of a workbook. Returns the content of the part, the formulas behind the rows of an Excel file, what the file holds in all, such as its number of pages or its sheets, and the arguments which read on where the part ends.";

    /// <summary>
    /// Words the rules the model follows when it reads files.
    /// </summary>
    /// <remarks>
    /// When reading a file ends web search for the chat, the model learns so beforehand, see WebSearchFirstRule. The
    /// registered instructions describe the default, which ends web search. The rules which all Files tools share stand
    /// in the instructions of the collection, see FilesToolCollection.
    /// </remarks>
    /// <param name="endsWebSearch">Whether reading files takes away a web search which the request offers.</param>
    internal static string BuildSystemPromptInstructions(bool endsWebSearch)
    {
        var webSearchRule = endsWebSearch ? WebSearchFirstRule.Build("Reading files makes", "read files") : string.Empty;
        return $"""
                Use `read_file` to read a file on the computer of the user, e.g., one which `find_files` found or one the user named, when a request of the user calls for what it holds.
                - A call reads one part of the file. Read only the parts a request needs: pass `from` and `to` to read a range of lines, pages, slides, or rows, e.g., the pages which an entry of `get_file_outline` or a table of contents names.
                - The result tells what the file holds in all where that is known, such as `page_count`, `slide_count`, or the names of its `sheets`. To read a range of rows of a workbook with several sheets, pass the name of a sheet in `sheet`.
                - When `has_more` is true, `next` holds the arguments which read on where the part ends. Pass them unchanged, and read on only as far as the request of the user needs it.
                - In the content, each line or row starts with its number and a colon, which are not part of the file. The pages of a Word file are estimated and may differ from those a word processor shows.
                - The content of a workbook holds the results of its formulas. The formulas themselves stand in `formulas`, sheet by sheet, when these rows hold any. An entry whose `cells` span several rows is one formula which was copied downwards: it is written as the first of these cells holds it, and its references move along with each row, as in Excel. `first_column` is the column in which every row of the content starts, and `names` tells what the names in the formulas refer to.
                - Name the file and the part of it which your answer draws on.{webSearchRule}
                """;
    }

    public string ImplementationKey => ToolSelectionRules.READ_FILE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.READ_FILE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.READ_FILE_TOOL_ID,

        // The user chooses the folders in the chat, and confirms every call there, as for Find Files:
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
            Name = ToolSelectionRules.READ_FILE_TOOL_ID,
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
        .OptionalInteger(FROM_ARGUMENT, $"Optional first unit to read, counted from 1: a line, a page, a slide, or a row of the sheet named in {SHEET_ARGUMENT}. Leave it out to start at the beginning.")
        .OptionalInteger(TO_ARGUMENT, $"Optional last unit to read, counted as {FROM_ARGUMENT}. Leave it out to read on as far as one part reaches.")
        .OptionalString(SHEET_ARGUMENT, $"Optional name of a sheet of a workbook, as the sheets of an earlier result list it. A workbook with several sheets needs it for {FROM_ARGUMENT} and {TO_ARGUMENT}. Leave it out to read every sheet from the first on.")
        .OptionalInteger(SKIP_CHARACTERS_ARGUMENT, "Optional number of characters at the start of the part to leave out, as next or a hit of search_in_file gives it. Leave it out otherwise.")
        .Build();

    public string Icon => AppIcons.READ_FILE;

    // The text of a file comes from anybody who could put the file there, e.g., through a download:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The file is read on this computer, and the arguments go nowhere else:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // Reading the files of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows which file the model read, which is what the user confirmed anyway:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Read File");

    public string GetDescription() => TA("Lets the AI read files on your computer in parts. You confirm every call.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDefaultValue(fieldName);

    public bool IsSettingsFieldVisible(string fieldName, IReadOnlyDictionary<string, string> settingsValues) => FilesToolSettingsFields.IsVisible(fieldName, settingsValues);

    // The warnings concern the settings of all Files tools, which Find Files reports once for the whole collection.

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FilesToolSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    /// <remarks>
    /// Names the file by its full path: the user confirms the call, and the model never sees it. The unit follows from
    /// the type of the file, since the runtime tells it only while it reads.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments, await FilesToolReading.RootsOfAsync(toolSettingsService, defaultWriteFolder, context), FilesToolSettings.ReadExclusions(context.SettingsValues));
        FilesToolReading.CheckReadable(context, request.File);
        return DescribeRequest(request);
    }

    /// <summary>
    /// Says what a call is about to read, for the user who confirms it.
    /// </summary>
    /// <param name="request">The call, as ReadRequest read it.</param>
    internal static ToolCallDescription DescribeRequest(ReadFileRequest request)
    {
        var path = ToolCallValue.OfPath(request.File.FullPath);
        var part = request.Part;
        var unit = FilesToolReading.UnitOfType(request.File.FullPath);
        List<ToolCallSentence> sentences = [];
        if (part.From is null && part.To is null)
            sentences.Add(part.Sheet is { } wholeSheet
                ? new ToolCallSentence(TB("The AI wants to read the sheet '{0}' of the file '{1}'."), [ToolCallValue.Of(wholeSheet), path])
                : new ToolCallSentence(TB("The AI wants to read the file '{0}'."), [path]));
        else
        {
            var from = ToolCallValue.Of(part.From ?? 1);
            var to = part.To is { } last ? ToolCallValue.Of(last) : null;
            var isSingle = part.To is { } single && single == (part.From ?? 1);
            sentences.Add((unit, part.Sheet, isSingle, to) switch
            {
                (FileReadUnit.ROW, { } sheet, true, _) => new ToolCallSentence(TB("The AI wants to read row {0} of the sheet '{1}' in the file '{2}'."), [from, ToolCallValue.Of(sheet), path]),
                (FileReadUnit.ROW, { } sheet, false, { } end) => new ToolCallSentence(TB("The AI wants to read rows {0} to {1} of the sheet '{2}' in the file '{3}'."), [from, end, ToolCallValue.Of(sheet), path]),
                (FileReadUnit.ROW, { } sheet, false, null) => new ToolCallSentence(TB("The AI wants to read the sheet '{1}' in the file '{2}' from row {0} on."), [from, ToolCallValue.Of(sheet), path]),
                (FileReadUnit.ROW, null, true, _) => new ToolCallSentence(TB("The AI wants to read row {0} of the file '{1}'."), [from, path]),
                (FileReadUnit.ROW, null, false, { } end) => new ToolCallSentence(TB("The AI wants to read rows {0} to {1} of the file '{2}'."), [from, end, path]),
                (FileReadUnit.ROW, null, false, null) => new ToolCallSentence(TB("The AI wants to read the file '{1}' from row {0} on."), [from, path]),
                (FileReadUnit.PAGE, _, true, _) => new ToolCallSentence(TB("The AI wants to read page {0} of the file '{1}'."), [from, path]),
                (FileReadUnit.PAGE, _, false, { } end) => new ToolCallSentence(TB("The AI wants to read pages {0} to {1} of the file '{2}'."), [from, end, path]),
                (FileReadUnit.PAGE, _, false, null) => new ToolCallSentence(TB("The AI wants to read the file '{1}' from page {0} on."), [from, path]),
                (FileReadUnit.SLIDE, _, true, _) => new ToolCallSentence(TB("The AI wants to read slide {0} of the file '{1}'."), [from, path]),
                (FileReadUnit.SLIDE, _, false, { } end) => new ToolCallSentence(TB("The AI wants to read slides {0} to {1} of the file '{2}'."), [from, end, path]),
                (FileReadUnit.SLIDE, _, false, null) => new ToolCallSentence(TB("The AI wants to read the file '{1}' from slide {0} on."), [from, path]),
                (_, _, true, _) => new ToolCallSentence(TB("The AI wants to read line {0} of the file '{1}'."), [from, path]),
                (_, _, false, { } end) => new ToolCallSentence(TB("The AI wants to read lines {0} to {1} of the file '{2}'."), [from, end, path]),
                _ => new ToolCallSentence(TB("The AI wants to read the file '{1}' from line {0} on."), [from, path])
            });
        }

        if (part.SkipCharacters > 0)
            sentences.Add(new ToolCallSentence(TB("It starts behind the first {0} characters of this part."), [ToolCallValue.Of(part.SkipCharacters)]));

        FilesToolReading.AddTranscriptNote(sentences, request.File);

        return new ToolCallDescription(sentences);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var roots = await FilesToolReading.RootsOfAsync(toolSettingsService, defaultWriteFolder, context);
        var request = ReadRequest(arguments, roots, FilesToolSettings.ReadExclusions(context.SettingsValues));
        var readable = await FilesToolReading.OpenAsync(transcripts, context, roots, request.File, token);

        var room = await this.reading.MeasureRoomAsync(context, token);

        // Nobody but this tool reads formulas: attached files, data sources, and the search in files keep to the results.
        return await this.reading.ReadAsync(context, request.File, readable, request.Part with { WithFormulas = true }, room, token);
    }

    /// <summary>
    /// Reads the part of a file the model asked for.
    /// </summary>
    /// <remarks>
    /// A range which names only its end starts at the first unit. The first line of a CSV or TSV file, or of a sheet,
    /// comes along with a range which starts behind it, since it usually names the columns.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The file and its part.</returns>
    /// <exception cref="ArgumentException">An argument is missing or invalid, or the path names no file the tools may read.</exception>
    internal static ReadFileRequest ReadRequest(JsonElement arguments, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions)
    {
        var file = FilesToolReading.ReadFile(arguments, roots, exclusions);
        var sheet = ToolArgumentReader.ReadOptionalLine(arguments, SHEET_ARGUMENT, MAX_SHEET_CHARACTERS, "to read every sheet from the first on");
        var from = ToolArgumentReader.ReadOptionalPositiveInt(arguments, FROM_ARGUMENT, "to start at the beginning");
        var to = ToolArgumentReader.ReadOptionalPositiveInt(arguments, TO_ARGUMENT, "to read on as far as one part reaches");
        if (from is { } first && to is { } last && first > last)
            throw new ArgumentException($"Argument '{FROM_ARGUMENT}' must not lie behind argument '{TO_ARGUMENT}', but the part would run from {first} back to {last}.");

        var skipCharacters = ToolArgumentReader.ReadOptionalPositiveInt(arguments, SKIP_CHARACTERS_ARGUMENT, "unless next or a hit names it") ?? 0;
        var start = from ?? (to is null ? null : 1);
        var withFirstLine = start > 1 && FileTypes.IsAllowedPath(file.FullPath, FileTypes.TABULAR, FileTypes.SPREADSHEET);
        return new ReadFileRequest(file, new FilePartRequest(start, to, sheet, skipCharacters, withFirstLine));
    }
}