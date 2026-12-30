using System.Text;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Reads a part of a file for a tool: no more than fits into the context window, filtered, with what the file holds in
/// all, and the part which follows.
/// </summary>
/// <remarks>
/// Any tool may read a file this way, one of the user as well as one which AI Studio downloaded. What differs between
/// them stays with the tool: how the model names the file, which source and levels it has, and how the user confirms the
/// call. FilePartJson then writes the part into the result, so that the model goes on in every file alike. The runtime
/// streams the file and filters its text while it reads, see RustService.ReadFilePartAsync, so a large file never lies in
/// memory as a whole.
/// </remarks>
/// <param name="rustService">Reads the file.</param>
/// <param name="contextWindowRoom">Counts how much of a part fits into the context window of the model.</param>
/// <param name="logger">The logger of the tool.</param>
internal sealed class FilePartReader(RustService rustService, ContextWindowRoom contextWindowRoom, ILogger logger)
{
    /// <summary>
    /// The room below which nothing is read at all: a part of a few words would tell the model nothing.
    /// </summary>
    internal const int LEAST_ROOM_TOKENS = 100;

    /// <summary>
    /// How many characters the runtime reads at most for each token of room: more than any tokenizer puts into a token,
    /// so that the room, not this bound, decides. What the room cannot take is cut afterward, see FitIntoRoomAsync.
    /// </summary>
    private const int MOST_CHARACTERS_PER_TOKEN = 8;

    /// <summary>
    /// How many characters a part keeps at least when it is cut to the room, for the same reason as LEAST_ROOM_TOKENS.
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
    /// Reads a part of a file.
    /// </summary>
    /// <remarks>
    /// Only the content and its formulas count against the room. A tool which puts more into its result, such as a
    /// citation, passes a room which is smaller by that.
    /// </remarks>
    /// <param name="context">The call.</param>
    /// <param name="file">The file.</param>
    /// <param name="request">The part to read.</param>
    /// <param name="maxCharacters">How many characters to read at most, whatever the room.</param>
    /// <param name="room">The room for the part, see ContextWindowRoom.MeasureAsync.</param>
    /// <param name="reportingScope">The action the content is filtered for, which the tool began within that of its call.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The part, or null when the room takes too little of it to be of any use. Below LEAST_ROOM_TOKENS, nothing is read.</returns>
    /// <exception cref="ArgumentException">The file has no such part.</exception>
    /// <exception cref="FileUnreadableException">The file cannot be read.</exception>
    public async Task<FilePartContent?> ReadAsync(ToolExecutionContext context, FileToRead file, FilePartRequest request, int maxCharacters, MeasuredRoom room, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        if (room.Tokens < LEAST_ROOM_TOKENS)
            return null;

        //
        // The runtime reads no more than the room can take at the most characters a token holds, so that a part never
        // takes more memory than its answer can use; what still does not fit is cut afterward:
        //
        if (room.Tokens is { } roomTokens)
            maxCharacters = (int)Math.Min(maxCharacters, (long)roomTokens * MOST_CHARACTERS_PER_TOKEN);

        var partRequest = request;
        var firstLineDidNotFit = false;
        var part = await rustService.ReadFilePartAsync(file.Path, partRequest, maxCharacters, reportingScope, file.ReportAs, token);

        //
        // A part which ended inside the first line of the file, which came along in front of it, such as the long head of
        // a wide table, holds nothing of what the model asked for. It is read again without that line:
        //
        if (part is { IsSuccess: true, RestOfPart: not null } && partRequest.WithFirstLine && !FilePartText.HoldsBody(part.Segments, partRequest))
        {
            partRequest = partRequest with { WithFirstLine = false };
            firstLineDidNotFit = true;
            part = await rustService.ReadFilePartAsync(file.Path, partRequest, maxCharacters, reportingScope, file.ReportAs, token);
        }

        if (!part.IsSuccess || part.Facts is not { } readFacts || part.End is not { } end)
            throw FilePartFailures.FailureOf(part);

        var facts = file.FactsOf(readFacts);
        var kept = room.Tokens is { } tokensLeft
            ? await this.FitIntoRoomAsync(context, facts, part.Segments, part.Formulas, partRequest, tokensLeft, token)
            : new KeptFilePart(part.Segments, null, false, part.Formulas);

        if (kept is null)
            return null;

        var content = FilePartText.Write(facts, kept.Segments, partRequest);
        var next = kept.Rest ?? part.RestOfPart ?? FollowingPart(facts, end, partRequest);
        logger.LogInformation("A part of a file was read. ToolCallId={ToolCallId}, Format={Format}, Unit={Unit}, CharacterCount={CharacterCount}, WasCutToTheRoom={WasCutToTheRoom}, HasMore={HasMore}, RoomTokens={RoomTokens}", context.ToolCallId, facts.Format, facts.Unit, content.Length, kept.Rest is not null, next is not null, room.Tokens);

        return new FilePartContent(facts, content, FilePartText.SectionsOf(facts, kept.Segments, partRequest), kept.Formulas, next, DescribeIssues(part, facts, firstLineDidNotFit || kept.LeftOutFirstLine, kept.Formulas));
    }

    /// <summary>
    /// The place of a sheet in its workbook, counted from 0, or -1 when there is none of this name.
    /// </summary>
    /// <param name="facts">The facts about the workbook.</param>
    /// <param name="sheet">The name of the sheet.</param>
    internal static int FindSheet(FileFacts facts, string sheet)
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
    /// <returns>What was kept, or null when not enough of the part fits.</returns>
    private async Task<KeptFilePart?> FitIntoRoomAsync(ToolExecutionContext context, FileFacts facts, IReadOnlyList<FilePartSegment> segments, FileFormulas? formulas, FilePartRequest request, int roomTokens, CancellationToken token)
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
                return null;

            kept = FilePartText.KeepWithin(facts, segments, request, target, formulas);
            if (!FilePartText.HoldsBody(kept.Segments, request))
                return null;
        }

        logger.LogWarning("A part of a file did not fit into the context window after {Attempts} attempts to cut it. ToolCallId={ToolCallId}, RoomTokens={RoomTokens}", MAX_FITTING_ATTEMPTS, context.ToolCallId, roomTokens);
        return null;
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
    private static FilePartRequest? FollowingPart(FileFacts facts, FilePartEnd end, FilePartRequest request) => end.IsComplete ? FollowingPart(facts, end.MoreFollows, request) : null;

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
}