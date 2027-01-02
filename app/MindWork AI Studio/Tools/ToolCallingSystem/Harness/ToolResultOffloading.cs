namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Replaces a large tool result by its beginning, once the caller stored it somewhere else, see IToolResultOffloader.
/// </summary>
internal static class ToolResultOffloading
{
    extension(IToolResultOffloader offloader)
    {
        /// <summary>
        /// Offers the result of a call to the caller, and leaves only its beginning when the caller took it.
        /// </summary>
        /// <remarks>
        /// What the model has not read does not count as read: neither the files nor the passages. What the tool brought into
        /// the chat stays, such as the restrictions, the sources, and the web addresses.
        /// </remarks>
        /// <param name="outcome">What the call left behind.</param>
        /// <param name="logger">The logger of the loop.</param>
        /// <param name="token">The cancellation token of the request.</param>
        /// <returns>The outcome as the model and the user get to see it.</returns>
        public async Task<ToolCallOutcome> OffloadAsync(ToolCallOutcome outcome, ILogger logger, CancellationToken token)
        {
            OffloadedToolResult? offloaded;
            try
            {
                var result = new OffloadableToolResult(outcome.Trace.ToolCallId, outcome.Trace.ToolId, outcome.Content, outcome.Passages)
                {
                    Restrictions = new(outcome.RequiredProviderConfidence, outcome.RequiredDataSecurity, outcome.RequiredOutboundDataRestriction, []),
                    Sources = outcome.Sources,
                    ReturnedWebAddresses = outcome.ReturnedWebAddresses,
                };

                offloaded = await offloader.OffloadAsync(result, token);
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                // The result is there, so the model rather reads too much than nothing:
                logger.LogError(exception, "A tool result could not be offloaded, so the model gets all of it. ToolId={ToolId}, ToolCallId={ToolCallId}, CharacterCount={CharacterCount}", outcome.Trace.ToolId, outcome.Trace.ToolCallId, outcome.Content.Length);
                return outcome;
            }

            if (offloaded is null)
                return outcome;

            var beginning = TakeBeginning(outcome.Content, offloaded.ShownCharacters);
            var content = $"The result has {outcome.Content.Length} characters. It is stored under the ID `{offloaded.Id}`, and only its first {beginning.Length} characters follow. {offloaded.ReadingHint}\n\n{beginning}";

            // The user reads what the model read, and the whole result does not stay in memory along with the chat:
            outcome.Trace.Result = content;
            outcome.Trace.JsonResult = null;
            return outcome with
            {
                Content = content,
                OffloadId = offloaded.Id,
                KnownFileContents = [],
                Passages = [],
            };
        }
    }

    /// <summary>
    /// Takes the beginning of a text, and never one half of a surrogate pair, which no JSON writer takes.
    /// </summary>
    private static string TakeBeginning(string text, int maxCharacters)
    {
        var length = Math.Clamp(maxCharacters, 0, text.Length);
        if (length > 0 && length < text.Length && char.IsHighSurrogate(text[length - 1]))
            length--;

        return text[..length];
    }
}