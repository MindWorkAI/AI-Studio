using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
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
public sealed class ReadFileTool(ToolSettingsService toolSettingsService, RustService rustService, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger<ReadFileTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ReadFileTool).Namespace, nameof(ReadFileTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ReadFileTool).Namespace, nameof(ReadFileTool));

    private const string PATH_ARGUMENT = "path";
    private const string SHEET_ARGUMENT = "sheet";
    private const string FROM_ARGUMENT = "from";
    private const string TO_ARGUMENT = "to";
    private const string SKIP_CHARACTERS_ARGUMENT = "skip_characters";

    /// <summary>
    /// How long the path of a file may be, label included.
    /// </summary>
    private const int MAX_PATH_CHARACTERS = 2_000;

    /// <summary>
    /// How long the name of a sheet may be. A spreadsheet program allows far less, but the facts name a sheet as the
    /// prompt injection filter left it, which may be longer.
    /// </summary>
    private const int MAX_SHEET_CHARACTERS = 500;

    /// <summary>
    /// How many characters the runtime reads at most for each token of room: more than any tokenizer puts into a token,
    /// so that the room, not this bound, decides. What the room cannot take is cut afterward, see FitIntoRoomAsync.
    /// </summary>
    private const int MOST_CHARACTERS_PER_TOKEN = 8;

    /// <summary>
    /// The room below which nothing is read at all: a part of a few words would tell the model nothing.
    /// </summary>
    private const int LEAST_ROOM_TOKENS = 100;

    /// <summary>
    /// How many characters a part keeps at least when it is cut to the room, for the same reason.
    /// </summary>
    private const int LEAST_CHARACTERS_OF_A_PART = 200;

    /// <summary>
    /// How often a part is cut and counted again until it fits into the room.
    /// </summary>
    private const int MAX_FITTING_ATTEMPTS = 8;

    /// <summary>
    /// The share of the characters which a count lets fit that a cut keeps, leaving room for a part whose rest takes more
    /// tokens per character than its average.
    /// </summary>
    private const int FITTING_PERCENT = 90;

    /// <summary>
    /// What the tool does, before the folders it reaches in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Read a part of a file on the computer of the user as text: lines of a text, code, or CSV file, pages of a PDF, Word, or OneNote file, slides of a presentation, or rows of a sheet of a workbook. Returns the content of the part, what the file holds in all, such as its number of pages or its sheets, and the arguments which read on where the part ends.";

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
                - A call reads one part of the file. Read only the parts a request needs: pass `from` and `to` to read a range of lines, pages, slides, or rows, e.g., the pages which a table of contents names.
                - The result tells what the file holds in all where that is known, such as `page_count`, `slide_count`, or the names of its `sheets`. To read a range of rows of a workbook with several sheets, pass the name of a sheet in `sheet`.
                - When `has_more` is true, `next` holds the arguments which read on where the part ends. Pass them unchanged, and read on only as far as the request of the user needs it.
                - In the content, each line or row starts with its number and a colon, which are not part of the file. The pages of a Word file are estimated and may differ from those a word processor shows.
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

    /// <summary>
    /// Describes the folders whose files this chat may read.
    /// </summary>
    /// <remarks>
    /// Without a folder, the tool stays out of the request, as Find Files does: the model should not learn about a tool
    /// which can only fail.
    /// </remarks>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var settingsValues = await toolSettingsService.GetSettingsAsync(definition);
        var roots = FilesRoots.Resolve(settingsValues, context.ChatThread, FolderList.HomeFolder);
        return roots.Roots.Count == 0 ? null : DescribeFolders(definition.Function, roots.Roots);
    }

    /// <inheritdoc />
    public async ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var settingsValues = await toolSettingsService.GetSettingsAsync(definition);
        return BuildSystemPromptInstructions(endsWebSearch: FilesToolSettings.ReadOutboundDataRestriction(settingsValues.GetValueOrDefault(FilesToolSettings.OUTBOUND_DATA_RESTRICTION_SETTING)) is not OutboundDataRestriction.UNRESTRICTED && WebSearchFirstRule.AppliesTo(context));
    }

    /// <summary>
    /// Lists the folders whose files the model may read in the description of the function, by their labels.
    /// </summary>
    /// <param name="function">The function as registered.</param>
    /// <param name="roots">The folders the tools reach, in the order to list them.</param>
    /// <returns>The function to offer in this request.</returns>
    internal static ToolFunctionDefinition DescribeFolders(ToolFunctionDefinition function, IReadOnlyList<FileSearchRoot> roots)
    {
        var description = new StringBuilder(DESCRIPTION);
        description.AppendLineLF();
        description.AppendLineLF();
        description.AppendLineLF($"The folders whose files you may read, by the label which the {PATH_ARGUMENT} of a file begins with. Each includes its subfolders:");
        foreach (var root in roots)
            description.AppendLineLF(root.IsHomeFolder ? $"- {root.Label} (the home folder of the user)" : $"- {root.Label}");

        return function with { DescriptionForLLM = description.ToString().TrimEnd() };
    }

    private static JsonElement BuildParameters() => ToolParameterSchemaBuilder.Create()
        .RequiredString(PATH_ARGUMENT, "The path of the file: the label of its folder, a slash, and the path inside the folder, with / between the names, as find_files writes it, e.g., ~/Documents/Offer.pdf.")
        .OptionalInteger(FROM_ARGUMENT, $"Optional first unit to read, counted from 1: a line, a page, a slide, or a row of the sheet named in {SHEET_ARGUMENT}. Leave it out to start at the beginning.")
        .OptionalInteger(TO_ARGUMENT, $"Optional last unit to read, counted as {FROM_ARGUMENT}. Leave it out to read on as far as one part reaches.")
        .OptionalString(SHEET_ARGUMENT, $"Optional name of a sheet of a workbook, as the sheets of an earlier result list it. A workbook with several sheets needs it for {FROM_ARGUMENT} and {TO_ARGUMENT}. Leave it out to read every sheet from the first on.")
        .OptionalInteger(SKIP_CHARACTERS_ARGUMENT, "Optional number of characters at the start of the part which an earlier result held already, as next gives it. Leave it out otherwise.")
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
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var roots = FilesRoots.Resolve(context.SettingsValues, context.ChatThread, FolderList.HomeFolder);
        var request = ReadRequest(arguments, roots.Roots, FilesToolSettings.ReadExclusions(context.SettingsValues));
        return ValueTask.FromResult<ToolCallDescription?>(DescribeRequest(request));
    }

    /// <summary>
    /// Says what a call is about to read, for the user who confirms it.
    /// </summary>
    /// <param name="request">The call, as ReadRequest read it.</param>
    internal static ToolCallDescription DescribeRequest(ReadFileRequest request)
    {
        var path = ToolCallValue.Of(request.File.FullPath);
        var part = request.Part;
        var unit = UnitOfType(request.File.FullPath);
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
            sentences.Add(new ToolCallSentence(TB("The AI received the first {0} characters of this part already, so it reads on behind them."), [ToolCallValue.Of(part.SkipCharacters)]));

        return new ToolCallDescription(sentences);
    }

    /// <summary>
    /// The unit a part of a file of this type counts, as far as its extension tells.
    /// </summary>
    /// <remarks>
    /// The pages of a Word file are estimated, but they are pages to the user all the same.
    /// </remarks>
    private static FileReadUnit UnitOfType(string path)
    {
        if (FileTypes.IsAllowedPath(path, FileTypes.PDF, FileTypes.ONENOTE, FileTypes.WORD))
            return FileReadUnit.PAGE;

        if (FileTypes.IsAllowedPath(path, FileTypes.POWER_POINT))
            return FileReadUnit.SLIDE;

        return FileTypes.IsAllowedPath(path, FileTypes.SPREADSHEET) ? FileReadUnit.ROW : FileReadUnit.LINE;
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        //
        // The folders are found again, the same way as when the tool was offered: the user may have changed the folders
        // of the chat or the settings meanwhile, or a folder may be gone:
        //
        var roots = FilesRoots.Resolve(context.SettingsValues, context.ChatThread, FolderList.HomeFolder);
        if (roots.Roots.Count == 0)
            throw new ToolExecutionBlockedException(TB("None of the folders chosen in this chat can be reached right now, so AI Studio did not read the file."));

        var request = ReadRequest(arguments, roots.Roots, FilesToolSettings.ReadExclusions(context.SettingsValues));

        // A file in a local data source is as sensitive as that data source says, see LocalFileRequirements:
        var dataSourceSecurity = context.SettingsManager.ConfigurationData.DataSourceSecurity;
        var dataSources = LocalFileRequirements.Create(context.SettingsManager.ConfigurationData.DataSources, dataSourceSecurity.MinimumOutboundDataRestriction).Of(request.File.FullPath);
        if (!context.ProviderConfidence.AllowsDataSourceConfidenceLevel(dataSources.Confidence))
            throw new ToolExecutionBlockedException(TB("The file lies in a data source which the current AI model may not see, so AI Studio did not read it."));

        //
        // The runtime reads no more than the room can take at the most characters a token holds, so that a part never
        // takes more memory than its answer can use; what still does not fit is cut afterward:
        //
        var room = await contextWindowRoom.MeasureAsync(context, token);
        var maxCharacters = FilesToolSettings.ReadMaxCharactersPerRead(context.SettingsValues);
        if (room.Tokens is { } roomTokens)
        {
            if (roomTokens < LEAST_ROOM_TOKENS)
                throw new ToolExecutionBlockedException(NoRoomMessage());

            maxCharacters = (int)Math.Min(maxCharacters, (long)roomTokens * MOST_CHARACTERS_PER_TOKEN);
        }

        string shownPath;
        FilePart part;
        var partRequest = request.Part;
        var firstLineDidNotFit = false;
        await using (var reportingScope = guardService.BeginAction())
        {
            shownPath = (await guardService.SanitizeAsync([new PromptInjectionText(request.File.DisplayPath, PromptInjectionSource.FileNames(request.File.Root.Label))], reportingScope))[0];
            part = await rustService.ReadFilePartAsync(request.File.FullPath, partRequest, maxCharacters, reportingScope, token);

            //
            // A part which ended inside the first line of the file, which came along in front of it, such as the long
            // head of a wide table, holds nothing of what the model asked for. It is read again without that line:
            //
            if (part is { IsSuccess: true, RestOfPart: not null } && partRequest.WithFirstLine && !FilePartText.HoldsBody(part.Segments, partRequest))
            {
                partRequest = partRequest with { WithFirstLine = false };
                firstLineDidNotFit = true;
                part = await rustService.ReadFilePartAsync(request.File.FullPath, partRequest, maxCharacters, reportingScope, token);
            }
        }

        if (!part.IsSuccess || part.Facts is not { } facts || part.End is not { } end)
            throw FailureOf(part);

        var kept = room.Tokens is { } tokensLeft
            ? await this.FitIntoRoomAsync(context, facts, part.Segments, partRequest, tokensLeft, token)
            : new KeptFilePart(part.Segments, null, false);

        var content = FilePartText.Write(facts, kept.Segments, partRequest);
        var ranges = FilePartText.RangesOf(facts, kept.Segments, partRequest);
        var next = kept.Rest ?? part.RestOfPart ?? FollowingPart(facts, end, partRequest);
        logger.LogInformation("A part of a file was read. ToolCallId={ToolCallId}, Format={Format}, Unit={Unit}, CharacterCount={CharacterCount}, WasCutToTheRoom={WasCutToTheRoom}, HasMore={HasMore}, RoomTokens={RoomTokens}", context.ToolCallId, facts.Format, facts.Unit, content.Length, kept.Rest is not null, next is not null, room.Tokens);

        //
        // The path alone tells something about the user, so even a part without content restricts the chat as the names
        // of files found do, see FindFilesTool.GetOutboundDataRequirement:
        //
        var restriction = FilesToolSettings.ReadOutboundDataRestriction(context.SettingsValues.GetValueOrDefault(FilesToolSettings.OUTBOUND_DATA_RESTRICTION_SETTING));
        return new ToolExecutionResult
        {
            JsonContent = DescribeResult(shownPath, facts, ranges, content, next, DescribeIssues(part, facts, firstLineDidNotFit || kept.LeftOutFirstLine)),
            Sources = [BuildSource(shownPath, request.File.FullPath, facts, ranges)],
            RequiredProviderConfidence = dataSources.Confidence > context.MinimumProviderConfidence ? dataSources.Confidence : context.MinimumProviderConfidence,

            // Of two equally strict levels, the data source is named, since it restricts the chat whatever the settings of the tools say:
            RequiredOutboundDataRestriction = dataSources.OutboundData.StricterOf(FindFilesTool.GetOutboundDataRequirement(fileCount: 1, restriction))
        };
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
        var path = ToolArgumentReader.ReadRequiredString(arguments, PATH_ARGUMENT);
        if (path.Length > MAX_PATH_CHARACTERS)
            throw new ArgumentException($"Argument '{PATH_ARGUMENT}' must be at most {MAX_PATH_CHARACTERS} characters long, but had {path.Length}.");

        if (path.Any(char.IsControl))
            throw new ArgumentException($"Argument '{PATH_ARGUMENT}' must not contain control characters such as line breaks.");

        var file = ResolveFile(roots, path, exclusions);
        var sheet = ToolArgumentReader.ReadOptionalLine(arguments, SHEET_ARGUMENT, MAX_SHEET_CHARACTERS, "to read every sheet from the first on");
        var from = ToolArgumentReader.ReadOptionalPositiveInt(arguments, FROM_ARGUMENT, "to start at the beginning");
        var to = ToolArgumentReader.ReadOptionalPositiveInt(arguments, TO_ARGUMENT, "to read on as far as one part reaches");
        if (from is { } first && to is { } last && first > last)
            throw new ArgumentException($"Argument '{FROM_ARGUMENT}' must not lie behind argument '{TO_ARGUMENT}', but the part would run from {first} back to {last}.");

        var skipCharacters = ToolArgumentReader.ReadOptionalPositiveInt(arguments, SKIP_CHARACTERS_ARGUMENT, "unless next names it") ?? 0;
        var start = from ?? (to is null ? null : 1);
        var withFirstLine = start > 1 && FileTypes.IsAllowedPath(file.FullPath, FileTypes.TABULAR, FileTypes.SPREADSHEET);
        return new ReadFileRequest(file, new FilePartRequest(start, to, sheet, skipCharacters, withFirstLine));
    }

    /// <summary>
    /// Finds the file a path names, or says why it names none the tools may read.
    /// </summary>
    /// <exception cref="ArgumentException">The path names no file the tools may read.</exception>
    private static FileSearchFile ResolveFile(IReadOnlyList<FileSearchRoot> roots, string path, IReadOnlyList<string> exclusions)
    {
        if (FileSearchRoots.TryResolveFile(roots, path, exclusions, out var file, out var issue) && file is not null)
            return file;

        throw new ArgumentException(issue switch
        {
            FileSearchFileIssue.UNKNOWN_FOLDER => $"Argument '{PATH_ARGUMENT}' must begin with the label of one of the listed folders and a slash, but '{path}' begins with none of {string.Join(", ", roots.Select(root => $"'{root.Label}'"))}.",
            FileSearchFileIssue.INVALID_PATH => $"Argument '{PATH_ARGUMENT}' holds '{path}', whose part behind the label is no path inside the folder: it is absolute, holds a '..', or begins with '~'.",
            FileSearchFileIssue.LEADS_OUTSIDE => $"The path '{path}' leads outside of its folder through a link, which the tool does not follow.",
            FileSearchFileIssue.NOT_FOUND => $"No file exists at '{path}'. find_files finds a file by its name.",
            FileSearchFileIssue.NOT_A_FILE => $"The path '{path}' names a folder, not a file. find_files lists the files inside it.",
            FileSearchFileIssue.LEFT_OUT => $"The file '{path}' is hidden, or excluded in the settings of the tools, so it stays out of reach.",
            FileSearchFileIssue.NONE => throw new UnreachableException($"The path '{path}' names a file, but the file was not returned."),
            _ => throw new UnreachableException($"The path '{path}' names no file, but for no known reason ({issue}).")
        });
    }

    /// <summary>
    /// Keeps as much of a part as fits into the room left in the context window, counted with the tokenizer which measured
    /// the room.
    /// </summary>
    /// <remarks>
    /// Each attempt cuts the part to the characters which the count of the last one lets fit, a little less, since tables
    /// and code take more tokens per character than the prose they are cut from. A part whose kept content would tell the
    /// model nothing is not returned at all.
    /// </remarks>
    /// <exception cref="ToolExecutionBlockedException">Not enough of the part fits.</exception>
    private async Task<KeptFilePart> FitIntoRoomAsync(ToolExecutionContext context, FileFacts facts, IReadOnlyList<FilePartSegment> segments, FilePartRequest request, int roomTokens, CancellationToken token)
    {
        var kept = new KeptFilePart(segments, null, false);
        for (var attempt = 0; attempt < MAX_FITTING_ATTEMPTS; attempt++)
        {
            var content = FilePartText.Write(facts, kept.Segments, request);
            var tokens = await contextWindowRoom.CountAsync(context, content, token);
            if (tokens <= roomTokens)
                return kept;

            // Without a count, a token is taken to hold one character, which it does in the text of most files:
            if (tokens is null && content.Length <= roomTokens)
                return kept;

            var fitting = tokens is { } counted ? content.Length * (long)roomTokens * FITTING_PERCENT / (100L * counted) : roomTokens;
            var target = (int)Math.Min(fitting, content.Length - 1L);
            if (target < LEAST_CHARACTERS_OF_A_PART)
                throw new ToolExecutionBlockedException(NoRoomMessage());

            kept = FilePartText.KeepWithin(facts, segments, request, target);
            if (!FilePartText.HoldsBody(kept.Segments, request))
                throw new ToolExecutionBlockedException(NoRoomMessage());
        }

        logger.LogWarning("A part of a file did not fit into the context window after {Attempts} attempts to cut it. ToolCallId={ToolCallId}, RoomTokens={RoomTokens}", MAX_FITTING_ATTEMPTS, context.ToolCallId, roomTokens);
        throw new ToolExecutionBlockedException(NoRoomMessage());
    }

    private static string NoRoomMessage() => TB("The context window of the current AI model is nearly full, so AI Studio did not read the file. A new chat has room for it.");

    /// <summary>
    /// The part which follows a part that arrived whole, or null when the file ends with it.
    /// </summary>
    /// <remarks>
    /// A range which ends before the file goes on behind its last unit. A sheet read to its end goes on with the next
    /// sheet of the workbook: the runtime reads a single sheet when a part names one, as the rest of a workbook does
    /// which stopped inside a sheet, see RustService.ReadFilePartAsync.
    /// </remarks>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="end">How the part ended.</param>
    /// <param name="request">The part as it was read.</param>
    internal static FilePartRequest? FollowingPart(FileFacts facts, FilePartEnd end, FilePartRequest request)
    {
        if (!end.IsComplete || !facts.Unit.HasUnits)
            return null;

        if (request.To is { } to && end.MoreFollows)
            return new FilePartRequest(to + 1, null, request.Sheet);

        if (request.Sheet is not { } sheet)
            return null;

        var normalizedSheet = sheet.Normalize(NormalizationForm.FormC);
        var index = facts.SheetNames.ToList().FindIndex(name => string.Equals(name.Normalize(NormalizationForm.FormC), normalizedSheet, StringComparison.Ordinal));
        return index >= 0 && index + 1 < facts.SheetNames.Count ? new FilePartRequest(Sheet: facts.SheetNames[index + 1]) : null;
    }

    /// <summary>
    /// What the model learns about a part besides its content.
    /// </summary>
    private static IReadOnlyList<string> DescribeIssues(FilePart part, FileFacts facts, bool leftOutFirstLine)
    {
        List<string> issues = [];
        if (leftOutFirstLine)
            issues.Add("The first line of the file, which usually names the columns, did not fit into this part and was left out.");

        if (part.FailedPages.Count > 0)
            issues.Add($"The pages {string.Join(", ", part.FailedPages)} could not be read and are missing in the content.");

        if (part.DetectedFormat is { Length: > 0 })
            issues.Add($"The content of the file does not match its extension. It was read as {facts.Format}.");

        return issues;
    }

    /// <summary>
    /// Writes the result for the model.
    /// </summary>
    /// <param name="shownPath">The path of the file as the model may read it, after the prompt injection filter.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="ranges">The ranges of units the content holds.</param>
    /// <param name="content">The content, see FilePartText.Write.</param>
    /// <param name="next">The part which follows, or null when the file ends with this one.</param>
    /// <param name="issues">What the model learns about the part besides its content.</param>
    internal static JsonObject DescribeResult(string shownPath, FileFacts facts, IReadOnlyList<FilePartRange> ranges, string content, FilePartRequest? next, IReadOnlyList<string> issues)
    {
        var description = new JsonObject
        {
            [PATH_ARGUMENT] = shownPath,
            ["format"] = facts.Format,
            ["unit"] = facts.Unit.ToString().ToLowerInvariant()
        };

        // The number of pages or slides is a fact of the document, and only what its reader knows exactly is told:
        if (facts is { UnitCount: { } pageCount, Unit: FileReadUnit.PAGE })
            description["page_count"] = pageCount;

        if (facts is { UnitCount: { } slideCount, Unit: FileReadUnit.SLIDE })
            description["slide_count"] = slideCount;

        if (facts.SheetNames.Count > 0)
            description["sheets"] = new JsonArray([..facts.SheetNames.Select(sheet => JsonValue.Create(sheet))]);

        if (facts.Unit.HasUnits)
        {
            var read = new JsonArray();
            foreach (var range in ranges)
            {
                var rangeDescription = new JsonObject();
                if (range.Sheet is { } sheet)
                    rangeDescription[SHEET_ARGUMENT] = sheet;

                rangeDescription[FROM_ARGUMENT] = range.From;
                rangeDescription[TO_ARGUMENT] = range.To;
                read.Add(rangeDescription);
            }

            description["read"] = read;
        }

        description["content"] = content;
        description["has_more"] = next is not null;
        if (next is not null)
        {
            var nextDescription = new JsonObject { [PATH_ARGUMENT] = shownPath };
            if (next.Sheet is { } sheet)
                nextDescription[SHEET_ARGUMENT] = sheet;

            if (next.From is { } from)
                nextDescription[FROM_ARGUMENT] = from;

            if (next.To is { } to)
                nextDescription[TO_ARGUMENT] = to;

            if (next.SkipCharacters > 0)
                nextDescription[SKIP_CHARACTERS_ARGUMENT] = next.SkipCharacters;

            description["next"] = nextDescription;
        }

        if (issues.Count == 0)
            return description;

        description["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);
        return description;
    }

    /// <summary>
    /// The part read, as the source of the answer, so that the user can open the file.
    /// </summary>
    /// <remarks>
    /// The title names the path as the model read it, after the prompt injection filter, and the range the content holds.
    /// The address holds the full path, which never reaches the model, see ToolCallHistoryNote; for a PDF file, it opens
    /// the first page of the part, as a passage of a local data source does.
    /// </remarks>
    /// <param name="shownPath">The path of the file as the model read it.</param>
    /// <param name="fullPath">The full path of the file.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="ranges">The ranges of units the content holds.</param>
    internal static Source BuildSource(string shownPath, string fullPath, FileFacts facts, IReadOnlyList<FilePartRange> ranges)
    {
        var address = SourceExtensions.CreateFileSourceUrl(fullPath);
        if (facts is { Format: "pdf", Unit: FileReadUnit.PAGE } && ranges is [{ From: var firstPage }, ..])
            address = $"{address}#page={firstPage.ToString(CultureInfo.InvariantCulture)}";

        return new Source(TitleOf(shownPath, facts.Unit, ranges), address, SourceOrigin.TOOL);
    }

    /// <summary>
    /// The title of a source: the path, and the range when the content holds a single one.
    /// </summary>
    private static string TitleOf(string shownPath, FileReadUnit unit, IReadOnlyList<FilePartRange> ranges)
    {
        if (ranges is not [var range])
            return shownPath;

        var from = range.From.ToString("N0", I18N.I.Culture);
        var to = range.To.ToString("N0", I18N.I.Culture);
        var isSingle = range.From == range.To;
        return (unit, range.Sheet, isSingle) switch
        {
            (FileReadUnit.PAGE or FileReadUnit.ESTIMATED_PAGE, _, true) => string.Format(TB("{0}, page {1}"), shownPath, from),
            (FileReadUnit.PAGE or FileReadUnit.ESTIMATED_PAGE, _, false) => string.Format(TB("{0}, pages {1} to {2}"), shownPath, from, to),
            (FileReadUnit.SLIDE, _, true) => string.Format(TB("{0}, slide {1}"), shownPath, from),
            (FileReadUnit.SLIDE, _, false) => string.Format(TB("{0}, slides {1} to {2}"), shownPath, from, to),
            (FileReadUnit.ROW, { } sheet, true) => string.Format(TB("{0}, sheet '{1}', row {2}"), shownPath, sheet, from),
            (FileReadUnit.ROW, { } sheet, false) => string.Format(TB("{0}, sheet '{1}', rows {2} to {3}"), shownPath, sheet, from, to),
            (FileReadUnit.ROW, null, true) => string.Format(TB("{0}, row {1}"), shownPath, from),
            (FileReadUnit.ROW, null, false) => string.Format(TB("{0}, rows {1} to {2}"), shownPath, from, to),
            (_, _, true) => string.Format(TB("{0}, line {1}"), shownPath, from),
            _ => string.Format(TB("{0}, lines {1} to {2}"), shownPath, from, to)
        };
    }

    /// <summary>
    /// Why a part could not be read, for the model.
    /// </summary>
    /// <remarks>
    /// A failure which the arguments caused, such as a range behind the end of the file, becomes an ArgumentException,
    /// whose text names what would have worked. A failure of the file, such as a damaged one, says what is wrong with it.
    /// The texts of the runtime go to the model only where they concern the arguments; the others may name the full path.
    /// </remarks>
    /// <param name="part">The part which failed.</param>
    private static Exception FailureOf(FilePart part) => part.FailureCode switch
    {
        FileExtractionErrorCode.CANCELLED => new OperationCanceledException(),
        FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS when part.End?.LastUnit is { } lastUnit => new ArgumentException($"Argument '{FROM_ARGUMENT}' lies behind the end of the file, whose last {UnitNameOf(part.Facts?.Unit)} is {lastUnit}."),
        FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS or FileExtractionErrorCode.RANGE_NOT_SUPPORTED or FileExtractionErrorCode.SHEET_NOT_FOUND or FileExtractionErrorCode.INVALID_REQUEST => new ArgumentException(part.FailureMessage ?? "The arguments do not fit this file."),
        FileExtractionErrorCode.PDF_ENCRYPTED => new FileUnreadableException("The file is protected by a password, so it cannot be read."),
        FileExtractionErrorCode.NOT_A_VALID_PDF or FileExtractionErrorCode.NOT_A_VALID_SPREADSHEET or FileExtractionErrorCode.NOT_A_VALID_DOCUMENT or FileExtractionErrorCode.FORMAT_DETECTION_FAILED or FileExtractionErrorCode.EXTENSION_MISMATCH => new FileUnreadableException("The file is damaged, or its content does not match its type, so it cannot be read."),
        FileExtractionErrorCode.EXECUTABLE_REJECTED => new FileUnreadableException("The file is a program, which the tool does not read."),
        FileExtractionErrorCode.UNSUPPORTED or FileExtractionErrorCode.NOT_TEXT_CONTENT => new FileUnreadableException("The tool cannot read files of this kind as text."),
        FileExtractionErrorCode.FILE_TOO_LARGE or FileExtractionErrorCode.PACKAGE_TOO_LARGE => new FileUnreadableException("The file is too large to be read."),
        FileExtractionErrorCode.FILE_LOCKED => new FileUnreadableException("Another program locks the file, so it cannot be read right now."),
        FileExtractionErrorCode.FILE_NOT_FOUND => new FileUnreadableException("The file was gone by the time it was to be read."),
        FileExtractionErrorCode.FILE_NOT_READABLE => new FileUnreadableException("The file cannot be read, e.g., for lack of permission."),
        FileExtractionErrorCode.NO_TEXT_EXTRACTED or FileExtractionErrorCode.NO_CONTENT or FileExtractionErrorCode.PAGE_EXTRACTION_FAILED => new FileUnreadableException("The file holds no text which the tool can read, e.g., because its pages are scanned images."),
        FileExtractionErrorCode.PDFIUM_UNAVAILABLE or FileExtractionErrorCode.PANDOC_UNAVAILABLE => new FileUnreadableException("A component which reading files of this kind needs is missing on this computer."),
        FileExtractionErrorCode.TIMEOUT => new FileUnreadableException("Reading the part of the file took too long."),
        _ => new FileUnreadableException("The file could not be read.")
    };

    /// <summary>
    /// The name of a unit in a text for the model.
    /// </summary>
    private static string UnitNameOf(FileReadUnit? unit) => unit switch
    {
        FileReadUnit.PAGE or FileReadUnit.ESTIMATED_PAGE => "page",
        FileReadUnit.SLIDE => "slide",
        FileReadUnit.ROW => "row",
        _ => "line"
    };
}