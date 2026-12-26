using System.Runtime.CompilerServices;

namespace AIStudio.Provider;

/// <summary>
/// Works on the stream of a whole answer.
/// </summary>
public static class ContentStreamExtensions
{
    /// <param name="answer">The chunks of one answer, without the thinking of the model.</param>
    extension(IAsyncEnumerable<ContentStreamChunk> answer)
    {
        /// <summary>
        /// Moves the reason why the provider ended the answer early into a chunk of its own at the very end.
        /// </summary>
        /// <remarks>
        /// For an answer without tools; with tools, ToolCallingLoop does the same for each of its rounds. A provider
        /// states the reason before the stream ends, while a part of the text may still be held back, see
        /// InlineThinkingSeparator. Only the end knows how much text there is to take back, and whether there is any
        /// answer. The early end is logged here, without the explanation of the provider, which may quote the conversation.
        /// </remarks>
        /// <param name="logger">The logger.</param>
        /// <param name="providerInstanceName">The name of the provider instance, for the log.</param>
        /// <param name="providerType">The type of the provider, for the log.</param>
        /// <param name="token">The cancellation token. After a stop by the user, the reason of the provider does not matter anymore.</param>
        /// <returns>The same chunks, followed by the one with the reason, when there is any.</returns>
        public async IAsyncEnumerable<ContentStreamChunk> WithEarlyEndLast(ILogger logger, string providerInstanceName, LLMProviders providerType, [EnumeratorCancellation] CancellationToken token = default)
        {
            EarlyAnswerEnd? earlyEnd = null;
            var characters = 0;
            var hasText = false;
            await foreach (var chunk in answer.WithCancellation(token))
            {
                characters += chunk.Content.Length;
                hasText |= !string.IsNullOrWhiteSpace(chunk.Content);
                if (chunk.EarlyEnd is null)
                {
                    yield return chunk;
                    continue;
                }

                earlyEnd = chunk.EarlyEnd;
                yield return chunk with { EarlyEnd = null };
            }

            if (earlyEnd is null || token.IsCancellationRequested)
                yield break;

            logger.LogWarning(
                "The provider ended the answer early. Reason={EarlyEndReason}, ProviderReason={ProviderReason}, HasText={HasText}, ProviderInstanceName={ProviderInstanceName}, ProviderType={ProviderType}",
                earlyEnd.Reason,
                earlyEnd.ProviderReason,
                hasText,
                providerInstanceName,
                providerType);

            yield return new ContentStreamChunk(string.Empty, [])
            {
                CharactersTakenBack = earlyEnd.TakesBackText ? characters : 0,
                EndsWithoutAnswer = earlyEnd.TakesBackText || !hasText,
                EarlyEnd = earlyEnd,
            };
        }
    }
}