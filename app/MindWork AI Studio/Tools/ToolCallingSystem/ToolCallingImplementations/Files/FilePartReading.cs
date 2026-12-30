using System.Text;
using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Reads a part of a file into the result of a tool: no more than fits into the context window, filtered, with what the
/// file holds in all, its source, and the arguments with which Read File reads on.
/// </summary>
/// <remarks>
/// Read File returns the part the model asked for, and Transcribe Audio and Video the start of a transcript, so both
/// results read the same, and the model goes on in either of them alike. The runtime streams the file and filters its text
/// while it reads, see RustService.ReadFilePartAsync, so a large file never lies in memory as a whole.
/// </remarks>
/// <param name="rustService">Reads the file.</param>
/// <param name="contextWindowRoom">Measures how much fits into the context window of the model.</param>
/// <param name="guardService">Filters the path, and reports what the filter removed.</param>
/// <param name="logger">The logger of the tool.</param>
internal sealed class FilePartReading(RustService rustService, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger logger)
{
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
    /// Measures how much of a file fits into the context window, before anything is read, or paid for.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The room, whose tokens are null when nobody knows how much fits.</returns>
    /// <exception cref="ToolExecutionBlockedException">The context window is nearly full.</exception>
    public async Task<MeasuredRoom> MeasureRoomAsync(ToolExecutionContext context, CancellationToken token)
    {
        var room = await contextWindowRoom.MeasureAsync(context, token);
        return room.Tokens < LEAST_ROOM_TOKENS ? throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage()) : room;
    }

    /// <summary>
    /// Reads a part of a file.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="file">The file the model named, which the result and its source name.</param>
    /// <param name="readable">What to read for it, see FilesToolReading.OpenAsync.</param>
    /// <param name="request">The part to read.</param>
    /// <param name="room">The room, see MeasureRoomAsync.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result of the tool.</returns>
    /// <exception cref="ArgumentException">The file has no such part.</exception>
    /// <exception cref="FileUnreadableException">The file cannot be read.</exception>
    /// <exception cref="ToolExecutionBlockedException">Not enough of the part fits into the context window.</exception>
    public async Task<ToolExecutionResult> ReadAsync(ToolExecutionContext context, FileSearchFile file, ReadableFile readable, FilePartRequest request, MeasuredRoom room, CancellationToken token)
    {
        //
        // The runtime reads no more than the room can take at the most characters a token holds, so that a part never
        // takes more memory than its answer can use; what still does not fit is cut afterward:
        //
        var maxCharacters = FilesToolSettings.ReadMaxCharactersPerRead(context.SettingsValues);
        if (room.Tokens is { } roomTokens)
            maxCharacters = (int)Math.Min(maxCharacters, (long)roomTokens * MOST_CHARACTERS_PER_TOKEN);

        // Before it is read, so that a change while it is read counts as one the model has not seen:
        var state = readable.IsTranscript ? null : FileState.Read(file.FullPath);

        string shownPath;
        FilePart part;
        var partRequest = request;
        var firstLineDidNotFit = false;
        await using (var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope))
        {
            shownPath = await FilesToolReading.ShownPathAsync(guardService, file, reportingScope);
            part = await rustService.ReadFilePartAsync(readable.TextPath, partRequest, maxCharacters, reportingScope, PromptInjectionSource.FileContent(file.FullPath), token);

            //
            // A part which ended inside the first line of the file, which came along in front of it, such as the long
            // head of a wide table, holds nothing of what the model asked for. It is read again without that line:
            //
            if (part is { IsSuccess: true, RestOfPart: not null } && partRequest.WithFirstLine && !FilePartText.HoldsBody(part.Segments, partRequest))
            {
                partRequest = partRequest with { WithFirstLine = false };
                firstLineDidNotFit = true;
                part = await rustService.ReadFilePartAsync(readable.TextPath, partRequest, maxCharacters, reportingScope, PromptInjectionSource.FileContent(file.FullPath), token);
            }
        }

        if (!part.IsSuccess || part.Facts is not { } readFacts || part.End is not { } end)
            throw FailureOf(part);

        var facts = readable.FactsOf(readFacts);
        var kept = room.Tokens is { } tokensLeft
            ? await this.FitIntoRoomAsync(context, facts, part.Segments, part.Formulas, partRequest, tokensLeft, token)
            : new KeptFilePart(part.Segments, null, false, part.Formulas);

        var content = FilePartText.Write(facts, kept.Segments, partRequest);
        var sections = FilePartText.SectionsOf(facts, kept.Segments, partRequest);
        IReadOnlyList<FilePartRange> ranges = [..sections.Select(section => section.Range).OfType<FilePartRange>()];
        var next = kept.Rest ?? part.RestOfPart ?? FollowingPart(facts, end, partRequest);
        logger.LogInformation("A part of a file was read. ToolCallId={ToolCallId}, Format={Format}, Unit={Unit}, CharacterCount={CharacterCount}, WasCutToTheRoom={WasCutToTheRoom}, HasMore={HasMore}, RoomTokens={RoomTokens}", context.ToolCallId, facts.Format, facts.Unit, content.Length, kept.Rest is not null, next is not null, room.Tokens);

        return new ToolExecutionResult
        {
            JsonContent = DescribeResult(shownPath, facts, ranges, content, next, DescribeIssues(part, facts, firstLineDidNotFit || kept.LeftOutFirstLine, kept.Formulas), kept.Formulas),
            Sources = [FilePassages.SourceOf(shownPath, file.FullPath, facts, ranges.Count > 0 ? ranges[0].From : null)],
            Passages = [..sections.Select(section => FilePassages.PassageOf(shownPath, file.FullPath, facts, section.Range, section.Text + FileFormulasDescription.WriteForUser(kept.Formulas, section.Range?.Sheet)))],
            RequiredProviderConfidence = FilesToolReading.RequiredConfidenceOf(readable.DataSources, context),
            RequiredOutboundDataRestriction = FilesToolReading.RequiredOutboundDataOf(readable.DataSources, context),
            KnownFileContents = state is not null && FindPosition(facts, partRequest) is { } from ? [new(state, [PartOf(facts, from, next)])] : [],
        };
    }

    /// <summary>
    /// The part of the file which the model knows once it read the result.
    /// </summary>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="from">Where the part begins.</param>
    /// <param name="next">The part which follows, or null when the file ends with this one.</param>
    private static KnownFilePart PartOf(FileFacts facts, FilePosition from, FilePartRequest? next) => new(from, next is null ? null : FindPosition(facts, next) ?? from);

    /// <summary>
    /// The place in the file where a part begins, or null when the file has no such sheet.
    /// </summary>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="request">The part.</param>
    private static FilePosition? FindPosition(FileFacts facts, FilePartRequest request)
    {
        var sheetIndex = request.Sheet is { } sheet ? FindSheet(facts, sheet) : 0;
        return sheetIndex < 0 ? null : new(sheetIndex, request.From ?? 1, request.SkipCharacters);
    }

    /// <summary>
    /// The place of a sheet in its workbook, counted from 0, or -1 when there is none of this name.
    /// </summary>
    private static int FindSheet(FileFacts facts, string sheet)
    {
        var normalizedSheet = sheet.Normalize(NormalizationForm.FormC);
        return facts.SheetNames.ToList().FindIndex(name => string.Equals(name.Normalize(NormalizationForm.FormC), normalizedSheet, StringComparison.Ordinal));
    }

    /// <summary>
    /// Keeps as much of a part as fits into the room left in the context window, counted with the tokenizer which measured
    /// the room.
    /// </summary>
    /// <remarks>
    /// Each attempt cuts the part to the characters which the count of the last one lets fit, a little less, since tables
    /// and code take more tokens per character than the prose they are cut from. A part whose kept content would tell the
    /// model nothing is not returned at all. The formulas of a workbook take room as its rows do, so both are counted
    /// together.
    /// </remarks>
    /// <exception cref="ToolExecutionBlockedException">Not enough of the part fits.</exception>
    private async Task<KeptFilePart> FitIntoRoomAsync(ToolExecutionContext context, FileFacts facts, IReadOnlyList<FilePartSegment> segments, FileFormulas? formulas, FilePartRequest request, int roomTokens, CancellationToken token)
    {
        var kept = new KeptFilePart(segments, null, false, formulas);
        for (var attempt = 0; attempt < MAX_FITTING_ATTEMPTS; attempt++)
        {
            var content = FilePartText.Write(facts, kept.Segments, request) + FilePartFormulas.Write(kept.Formulas);
            var tokens = await contextWindowRoom.CountAsync(context, content, token);
            if (tokens <= roomTokens)
                return kept;

            // Without a count, a token is taken to hold one character, which it does in the text of most files:
            if (tokens is null && content.Length <= roomTokens)
                return kept;

            var fitting = tokens is { } counted ? content.Length * (long)roomTokens * FITTING_PERCENT / (100L * counted) : roomTokens;
            var target = (int)Math.Min(fitting, content.Length - 1L);
            if (target < LEAST_CHARACTERS_OF_A_PART)
                throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

            kept = FilePartText.KeepWithin(facts, segments, request, target, formulas);
            if (!FilePartText.HoldsBody(kept.Segments, request))
                throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());
        }

        logger.LogWarning("A part of a file did not fit into the context window after {Attempts} attempts to cut it. ToolCallId={ToolCallId}, RoomTokens={RoomTokens}", MAX_FITTING_ATTEMPTS, context.ToolCallId, roomTokens);
        throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());
    }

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
    internal static FilePartRequest? FollowingPart(FileFacts facts, FilePartEnd end, FilePartRequest request) => end.IsComplete ? FollowingPart(facts, end.MoreFollows, request) : null;

    /// <summary>
    /// The part which follows a part that was read or searched whole, or null when the file ends with it: behind the last
    /// unit of a range which ends before the file, or the sheet after a sheet.
    /// </summary>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="moreFollows">Whether the file holds content behind the range of the part.</param>
    /// <param name="request">The part as it was read or searched.</param>
    internal static FilePartRequest? FollowingPart(FileFacts facts, bool moreFollows, FilePartRequest request)
    {
        if (!facts.Unit.HasUnits)
            return null;

        if (request.To is { } to && moreFollows)
            return new FilePartRequest(to + 1, null, request.Sheet);

        if (request.Sheet is not { } sheet)
            return null;

        var index = FindSheet(facts, sheet);
        return index >= 0 && index + 1 < facts.SheetNames.Count ? new FilePartRequest(Sheet: facts.SheetNames[index + 1]) : null;
    }

    /// <summary>
    /// What the model learns about a part besides its content.
    /// </summary>
    private static IReadOnlyList<string> DescribeIssues(FilePart part, FileFacts facts, bool leftOutFirstLine, FileFormulas? formulas)
    {
        List<string> issues = [];
        if (leftOutFirstLine)
            issues.Add("The first line of the file, which usually names the columns, did not fit into this part and was left out.");

        if (part.FailedPages.Count > 0)
            issues.Add($"The pages {string.Join(", ", part.FailedPages)} could not be read and are missing in the content.");

        if (part.DetectedFormat is { Length: > 0 })
            issues.Add($"The content of the file does not match its extension. It was read as {facts.Format}.");

        issues.AddRange(FilePartFormulas.DescribeIssues(formulas));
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
    /// <param name="formulas">The formulas behind the rows of a workbook, or null when there are none.</param>
    internal static JsonObject DescribeResult(string shownPath, FileFacts facts, IReadOnlyList<FilePartRange> ranges, string content, FilePartRequest? next, IReadOnlyList<string> issues, FileFormulas? formulas = null)
    {
        var description = new JsonObject
        {
            [FilesToolReading.PATH_ARGUMENT] = shownPath,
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
        {
            var read = new JsonArray();
            foreach (var range in ranges)
            {
                var rangeDescription = new JsonObject();
                if (range.Sheet is { } sheet)
                    rangeDescription[FilePartArguments.SHEET_ARGUMENT] = sheet;

                rangeDescription[FilePartArguments.FROM_ARGUMENT] = range.From;
                rangeDescription[FilePartArguments.TO_ARGUMENT] = range.To;
                read.Add(rangeDescription);
            }

            description["read"] = read;
        }

        description["content"] = content;
        if (FilePartFormulas.Describe(formulas) is { } formulasDescription)
            description[FilePartFormulas.FIELD] = formulasDescription;

        description["has_more"] = next is not null;
        if (next is not null)
        {
            var nextDescription = new JsonObject { [FilesToolReading.PATH_ARGUMENT] = shownPath };
            if (next.Sheet is { } sheet)
                nextDescription[FilePartArguments.SHEET_ARGUMENT] = sheet;

            if (next.From is { } from)
                nextDescription[FilePartArguments.FROM_ARGUMENT] = from;

            if (next.To is { } to)
                nextDescription[FilePartArguments.TO_ARGUMENT] = to;

            if (next.SkipCharacters > 0)
                nextDescription[FilePartArguments.SKIP_CHARACTERS_ARGUMENT] = next.SkipCharacters;

            description["next"] = nextDescription;
        }

        if (issues.Count == 0)
            return description;

        description["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);
        return description;
    }

    /// <summary>
    /// Why a part could not be read, for the model.
    /// </summary>
    /// <remarks>
    /// A range behind the end of the file names the last unit there is, where the runtime knows it.
    /// </remarks>
    /// <param name="part">The part which failed.</param>
    internal static Exception FailureOf(FilePart part) => part is { FailureCode: FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS, End.LastUnit: { } lastUnit }
        ? new ArgumentException($"Argument '{FilePartArguments.FROM_ARGUMENT}' lies behind the end of the file, whose last {FileUnitNames.UnitNameOf(part.Facts?.Unit)} is {lastUnit}.")
        : FilePartFailures.FailureOf(part.FailureCode, part.FailureMessage);
}