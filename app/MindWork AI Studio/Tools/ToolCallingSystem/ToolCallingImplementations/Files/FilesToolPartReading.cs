using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Reads a part of a file of the user into the result of a Files tool: the part under the path of the file, its source and
/// passages, the levels which its data sources demand, and what the AI knows of the file afterward.
/// </summary>
/// <remarks>
/// Read File returns the part the model asked for, and Transcribe Audio and Video the start of a transcript, so both
/// results read the same, and the model goes on in either of them alike. How a part is read and shortened, see
/// FilePartReader, which other tools use as well.
/// </remarks>
/// <param name="rustService">Reads the file.</param>
/// <param name="contextWindowRoom">Measures how much fits into the context window of the model.</param>
/// <param name="guardService">Filters the path, and reports what the filter removed.</param>
/// <param name="logger">The logger of the tool.</param>
internal sealed class FilesToolPartReading(RustService rustService, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger logger)
{
    private readonly FilePartReader reader = new(rustService, contextWindowRoom, logger);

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
        return room.Tokens < FilePartReader.LEAST_ROOM_TOKENS ? throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage()) : room;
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
        // Before it is read, so that a change while it is read counts as one the model has not seen:
        var state = readable.IsTranscript ? null : FileState.Read(file.FullPath);

        string shownPath;
        FilePartContent? part;
        await using (var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope))
        {
            shownPath = await FilesToolReading.ShownPathAsync(guardService, file, reportingScope);
            part = await this.reader.ReadAsync(context, readable.ToRead(file), request, FilesToolSettings.ReadMaxCharactersPerRead(context.SettingsValues), room, reportingScope, token);
        }

        if (part is null)
            throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

        var description = new JsonObject { [FilesToolReading.PATH_ARGUMENT] = shownPath };
        FilePartJson.AddPart(description, part, new JsonObject { [FilesToolReading.PATH_ARGUMENT] = shownPath });

        return new ToolExecutionResult
        {
            JsonContent = description,
            Sources = [FilePassages.SourceOf(shownPath, file.FullPath, part.Facts, part.Ranges.FirstOrDefault()?.From)],
            Passages = [..part.Sections.Select(section => FilePassages.PassageOf(shownPath, file.FullPath, part.Facts, section.Range, section.Text + FileFormulasDescription.WriteForUser(part.Formulas, section.Range?.Sheet)))],
            RequiredProviderConfidence = FilesToolReading.RequiredConfidenceOf(readable.DataSources, context),
            RequiredOutboundDataRestriction = FilesToolReading.RequiredOutboundDataOf(readable.DataSources, context),
            KnownFileContents = state is not null && FindPosition(part.Facts, request) is { } from ? [new(state, [PartOf(part.Facts, from, part.Next)])] : [],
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
        var sheetIndex = request.Sheet is { } sheet ? FilePartReader.FindSheet(facts, sheet) : 0;
        return sheetIndex < 0 ? null : new(sheetIndex, request.From ?? 1, request.SkipCharacters);
    }
}