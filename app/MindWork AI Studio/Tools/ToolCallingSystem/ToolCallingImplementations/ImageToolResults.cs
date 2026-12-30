using System.Text.Json.Nodes;

using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// What the tools share which hand an image to another model: Read Image and Ask About Attached Image.
/// </summary>
internal static class ImageToolResults
{
    /// <summary>
    /// How long a question may be: long enough for a few sentences, too short to hand over a document.
    /// </summary>
    public const int MAX_QUESTION_CHARACTERS = 1_000;

    /// <summary>
    /// The room below which no model looks at an image at all: what it writes would not fit.
    /// </summary>
    public const int LEAST_ROOM_TOKENS = 200;

    /// <summary>
    /// How many characters a result keeps at least when it is cut to the room: less would tell the model nothing.
    /// </summary>
    private const int LEAST_CHARACTERS = 200;

    /// <summary>
    /// How often a result is cut and counted again until it fits into the room.
    /// </summary>
    private const int MAX_FITTING_ATTEMPTS = 8;

    /// <summary>
    /// The share of the characters which a count lets fit that a cut keeps, see ReadFileTool.
    /// </summary>
    private const int FITTING_PERCENT = 90;

    /// <summary>
    /// Keeps as much of what a model said about an image as the limit allows and as fits into the room left in the context window.
    /// </summary>
    /// <remarks>
    /// Counted is the whole result as the model gets it. Each attempt takes away what the last count says is too much, a
    /// little more, see ReadFileTool.
    /// </remarks>
    /// <param name="contextWindowRoom">Counts the result.</param>
    /// <param name="context">The context of the call.</param>
    /// <param name="maxCharacters">How many characters the texts may have together.</param>
    /// <param name="roomTokens">The room left in the context window; null when nobody knows it.</param>
    /// <param name="keepWithin">Shortens the texts to a number of characters.</param>
    /// <param name="describeResult">Writes the result for the model.</param>
    /// <param name="logger">Notes that nothing fits although a part should.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What fits, or null when that is not enough to be of any use.</returns>
    public static async Task<KeptImageDescription?> FitIntoRoomAsync(ContextWindowRoom contextWindowRoom, ToolExecutionContext context, int maxCharacters, int? roomTokens, Func<int, KeptImageDescription> keepWithin, Func<KeptImageDescription, JsonObject> describeResult, ILogger logger, CancellationToken token)
    {
        var kept = keepWithin(maxCharacters);
        if (roomTokens is not { } room)
            return kept;

        for (var attempt = 0; attempt < MAX_FITTING_ATTEMPTS; attempt++)
        {
            var content = describeResult(kept).ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS);
            var tokens = await contextWindowRoom.CountAsync(context, content, token);

            // Without a count, a token is taken to hold one character, as Read File does:
            if ((tokens ?? content.Length) <= room)
                return kept;

            var fitting = tokens is { } counted ? content.Length * (long)room * FITTING_PERCENT / (100L * counted) : room;
            var target = kept.CharacterCount - (content.Length - fitting);
            if (target < LEAST_CHARACTERS)
                return null;

            kept = keepWithin((int)target);
        }

        logger.LogWarning("What a model said about an image did not fit into the context window after {Attempts} attempts to cut it. ToolCallId={ToolCallId}, RoomTokens={RoomTokens}", MAX_FITTING_ATTEMPTS, context.ToolCallId, room);
        return null;
    }

    /// <summary>
    /// Why no model could look at an image, for the model of the chat.
    /// </summary>
    /// <param name="error">What went wrong while the image was prepared.</param>
    public static FileUnreadableException UnreadableImage(ModelImageErrorCode error) => new(error switch
    {
        ModelImageErrorCode.FILE_NOT_FOUND => "The image was gone by the time it was to be read.",
        ModelImageErrorCode.FILE_NOT_READABLE => "The image cannot be read, e.g., for lack of permission.",
        ModelImageErrorCode.UNSUPPORTED_FORMAT => "The tool cannot read images of this type.",
        ModelImageErrorCode.CONTENT_MISMATCH or ModelImageErrorCode.NOT_DECODABLE => "The image is damaged, or its content does not match its type, so it cannot be read.",
        ModelImageErrorCode.TOO_MANY_PIXELS or ModelImageErrorCode.BUDGET_NOT_REACHABLE => "The image is too large to be read.",
        _ => "The image could not be read."
    });
}