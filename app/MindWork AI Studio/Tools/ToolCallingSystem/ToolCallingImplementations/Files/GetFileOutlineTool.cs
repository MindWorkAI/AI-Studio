using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Shows what a file on the computer of the user holds and where: its format, its number of pages, slides, or lines,
/// the sheets of a workbook, and its outline, such as the bookmarks of a PDF file or the headings of a Word file.
/// </summary>
/// <remarks>
/// The runtime makes the outline with the readers which Read File uses, and filters its titles for prompt injections, see
/// RustService.ReadFileOutlineAsync. Each entry names the unit where it starts, so the model reads the part it needs
/// with Read File instead of the whole file. A long outline comes in pages, without state, as "Paging Without State" in
/// documentation/Tools.md describes. The file is named, checked, and confirmed as for Read File, see FilesToolReading.
/// </remarks>
public sealed class GetFileOutlineTool(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, RustService rustService, FileTranscriptService transcripts, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger<GetFileOutlineTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(GetFileOutlineTool).Namespace, nameof(GetFileOutlineTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(GetFileOutlineTool).Namespace, nameof(GetFileOutlineTool));

    private const string PATH_ARGUMENT = FilesToolReading.PATH_ARGUMENT;
    private const string PAGE_ARGUMENT = "page";

    /// <summary>
    /// How many entries of an outline a page holds.
    /// </summary>
    internal const int ENTRIES_PER_PAGE = 200;

    /// <summary>
    /// How many pages of an outline the model may turn. Each page makes the runtime walk through the outline again, and
    /// an outline of thousands of entries tells less than reading the parts it points to.
    /// </summary>
    internal const int MAX_PAGES = 25;

    /// <summary>
    /// How long a title may be. A heading of a Word file may be a whole paragraph, and the outline is to show where things
    /// stand, not what they say.
    /// </summary>
    internal const int MAX_TITLE_CHARACTERS = 300;

    /// <summary>
    /// The room below which no outline is read at all.
    /// </summary>
    private const int LEAST_ROOM_TOKENS = 100;

    /// <summary>
    /// What the tool does, before the folders it reaches in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Show what a file on the computer of the user holds and where: its format, its number of pages, slides, or lines where known, the sheets of a workbook with their rows, and its outline, such as the bookmarks of a PDF file, the headings of a Word, Markdown, or LaTeX file, the titles of the slides of a presentation, or the pages of a OneNote section. Each entry names the unit where it starts, which read_file reads from.";

    /// <summary>
    /// Words the rules the model follows when it looks at outlines.
    /// </summary>
    /// <remarks>
    /// When an outline ends web search for the chat, the model learns so beforehand, see WebSearchFirstRule. The
    /// registered instructions describe the default, which ends web search.
    /// </remarks>
    /// <param name="endsWebSearch">Whether an outline takes away a web search which the request offers.</param>
    internal static string BuildSystemPromptInstructions(bool endsWebSearch)
    {
        var webSearchRule = endsWebSearch ? WebSearchFirstRule.Build("Looking at the outline of a file makes", "look at the outlines of files") : string.Empty;
        return $"""
                Use `get_file_outline` to see what a file on the computer of the user holds and where before you read a long one, e.g., a PDF file of many pages or a workbook of several sheets.
                - The entries of the outline are the bookmarks of a PDF file, the headings of a Word, Markdown, or LaTeX file, the titles of slides, the pages of a OneNote section, or the sheets of a workbook. `from` and `to` of an entry are the units where it starts and ends, which `read_file` takes as they are; `sheet` names a sheet as `read_file` takes it.
                - Many files have no outline, such as a plain text file or a PDF file without bookmarks. Read such a file with `read_file`, from the start or in ranges.
                - When `has_more` is true, pass the next `page` to see further entries.{webSearchRule}
                """;
    }

    public string ImplementationKey => ToolSelectionRules.GET_FILE_OUTLINE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.GET_FILE_OUTLINE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.GET_FILE_OUTLINE_TOOL_ID,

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
            Name = ToolSelectionRules.GET_FILE_OUTLINE_TOOL_ID,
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
        .OptionalInteger(PAGE_ARGUMENT, $"Optional page of the outline, starting at 1, with {ENTRIES_PER_PAGE} entries each, up to page {MAX_PAGES}. Leave it out to get the first page.")
        .Build();

    public string Icon => AppIcons.FILE_OUTLINE;

    // The titles of a file come from anybody who could put the file there, e.g., through a download:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The file is read on this computer, and the arguments go nowhere else:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // Reading the files of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows which file the model looked at, which is what the user confirmed anyway:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("File Outline");

    public string GetDescription() => TA("Lets the AI see what a file on your computer holds and where, such as its pages and headings. You confirm every call.");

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

        var path = ToolCallValue.OfPath(request.File.FullPath);
        List<ToolCallSentence> sentences =
        [
            request.Page == 1
                ? new ToolCallSentence(TB("The AI wants to see the outline of the file '{0}'."), [path])
                : new ToolCallSentence(TB("The AI wants to see page {0} of the outline of the file '{1}'."), [ToolCallValue.Of(request.Page), path])
        ];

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

        string shownPath;
        FileOutline outline;
        await using (var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope))
        {
            shownPath = await FilesToolReading.ShownPathAsync(guardService, request.File, reportingScope);
            outline = await rustService.ReadFileOutlineAsync(readable.TextPath, (request.Page - 1) * ENTRIES_PER_PAGE, ENTRIES_PER_PAGE, reportingScope, PromptInjectionSource.FileContent(request.File.FullPath), token);
        }

        if (!outline.IsSuccess || outline.Outline is not { } response)
            throw FilePartFailures.FailureOf(outline.FailureCode, outline.FailureMessage);

        response.Format = readable.FormatOf(response.Format);
        if (request.Page > 1 && response.Entries.Count == 0)
            throw new ArgumentException($"Argument '{PAGE_ARGUMENT}' lies behind the end of the outline, which ends on an earlier page.");

        var description = DescribeResult(shownPath, response, request.Page, outline.DetectedFormat is { Length: > 0 });
        if (room.Tokens is { } roomTokens && await contextWindowRoom.CountAsync(context, description.ToJsonString(), token) > roomTokens)
            throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

        logger.LogInformation("The outline of a file was read. ToolCallId={ToolCallId}, Format={Format}, Unit={Unit}, EntryCount={EntryCount}, Page={Page}, HasMore={HasMore}", context.ToolCallId, response.Format, response.ParsedUnit, response.Entries.Count, request.Page, response.HasMore);
        return new ToolExecutionResult
        {
            JsonContent = description,
            Sources = [new Source(shownPath, SourceExtensions.CreateFileSourceUrl(request.File.FullPath), SourceOrigin.TOOL)],
            RequiredProviderConfidence = FilesToolReading.RequiredConfidenceOf(readable.DataSources, context),
            RequiredOutboundDataRestriction = FilesToolReading.RequiredOutboundDataOf(readable.DataSources, context)
        };
    }

    /// <summary>
    /// Reads the outline the model asked for.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The file and the page of its outline.</returns>
    /// <exception cref="ArgumentException">An argument is missing or invalid, or the path names no file the tools may read.</exception>
    internal static FileOutlineRequest ReadRequest(JsonElement arguments, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions)
    {
        var file = FilesToolReading.ReadFile(arguments, roots, exclusions);
        var page = ToolArgumentReader.ReadOptionalPositiveInt(arguments, PAGE_ARGUMENT, "to get the first page") ?? 1;
        if (page > MAX_PAGES)
            throw new ArgumentException($"Argument '{PAGE_ARGUMENT}' must be at most {MAX_PAGES}, but was {page}. read_file reads any part of the file, also one which the outline names no more.");

        return new FileOutlineRequest(file, page);
    }

    /// <summary>
    /// Writes the result for the model.
    /// </summary>
    /// <remarks>
    /// The entries of a workbook are its sheets, named as Read File takes them; all other entries have a title and a
    /// level. Their units are named as the arguments of Read File, so the model passes them on as they are.
    /// </remarks>
    /// <param name="shownPath">The path of the file as the model may read it, after the prompt injection filter.</param>
    /// <param name="outline">The outline the runtime made.</param>
    /// <param name="page">The page of the outline.</param>
    /// <param name="contentDoesNotMatchExtension">Whether the runtime read the file as another format than its extension says.</param>
    internal static JsonObject DescribeResult(string shownPath, FileOutlineResponse outline, int page, bool contentDoesNotMatchExtension)
    {
        var unit = outline.ParsedUnit;
        var description = new JsonObject
        {
            [PATH_ARGUMENT] = shownPath,
            ["format"] = outline.Format,
            ["unit"] = FileUnitNames.UnitIdOf(unit)
        };

        // Only what the reader of the file knows exactly is told, so the estimated pages of a Word file are not:
        var countName = unit switch
        {
            FileReadUnit.PAGE => "page_count",
            FileReadUnit.SLIDE => "slide_count",
            FileReadUnit.LINE => "line_count",
            _ => null
        };

        if (outline.UnitCount is { } unitCount && countName is not null)
            description[countName] = unitCount;

        if (outline.FirstLine is { } firstLine)
            description["first_line"] = Shortened(firstLine);

        var entries = new JsonArray();
        foreach (var entry in outline.Entries)
            entries.Add(DescribeEntry(entry, unit));

        description["entries"] = entries;
        description[PAGE_ARGUMENT] = page;
        description["has_more"] = outline.HasMore && page < MAX_PAGES;

        List<string> issues = [];
        if (outline.Entries.Count == 0)
            issues.Add("The file has no outline. read_file reads it from the start, or in ranges.");

        if (outline.HasMore && page == MAX_PAGES)
            issues.Add($"The outline goes on behind page {MAX_PAGES}, which is the last page this tool shows. read_file reads the parts of the file behind it.");

        if (contentDoesNotMatchExtension)
            issues.Add($"The content of the file does not match its extension. It was read as {outline.Format}.");

        if (issues.Count > 0)
            description["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);

        return description;
    }

    /// <summary>
    /// Writes an entry of the outline for the model.
    /// </summary>
    private static JsonObject DescribeEntry(FileOutlineEntry entry, FileReadUnit unit)
    {
        var description = new JsonObject();
        if (unit is FileReadUnit.ROW)
            description["sheet"] = entry.Title;
        else
        {
            if (entry.Title.Length > 0)
                description["title"] = Shortened(entry.Title);

            description["level"] = entry.Level;
        }

        if (entry.FirstUnit is { } first)
            description["from"] = first;

        if (entry.LastUnit is { } last)
            description["to"] = last;

        return description;
    }

    /// <summary>
    /// A title of at most MAX_TITLE_CHARACTERS characters, marked by an ellipsis where it was cut.
    /// </summary>
    /// <remarks>
    /// The title passed the prompt injection filter as a whole, so a part of it holds nothing the filter would remove.
    /// </remarks>
    internal static string Shortened(string title)
    {
        if (title.Length <= MAX_TITLE_CHARACTERS)
            return title;

        var length = char.IsLowSurrogate(title[MAX_TITLE_CHARACTERS - 1]) ? MAX_TITLE_CHARACTERS - 2 : MAX_TITLE_CHARACTERS - 1;
        return $"{title[..length].TrimEnd()}…";
    }
}