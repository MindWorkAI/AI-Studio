using System.Runtime.CompilerServices;
using System.Text;

using AIStudio.Chat;

namespace AIStudio.Provider;

/// <summary>
/// Takes the thinking out of one message of a model while it streams, so that only the answer reaches its text.
/// </summary>
/// <remarks>
/// A server which leaves the thinking in the answer passes it on between the markers of InlineThinking. Every
/// chunk of such thinking leaves as a chunk without text which says that the model reasons, just like the
/// reasoning of a provider which separates it, cf. ContentStreamChunk.IsReasoning. The thinking itself is
/// dropped, and only the few characters which may still become a marker wait for the next chunk.<br/><br/>
/// One separator serves one message. Every round of tool calls starts a message of its own, which the model may
/// open with thinking again. Whoever streams the message calls Complete once it ends.
/// </remarks>
public sealed class InlineThinkingSeparator
{
    /// <summary>
    /// The characters which wait for the next chunk.
    /// </summary>
    /// <remarks>
    /// Before the answer, the white space and what may be the beginning of a marker; while the model thinks, what
    /// may be the beginning of the closing marker; in the answer of gpt-oss, what may be a token which ends it.
    /// </remarks>
    private readonly StringBuilder held = new();

    /// <summary>
    /// The part of the message which the stream has reached.
    /// </summary>
    private Part part = Part.BEFORE_ANSWER;

    /// <summary>
    /// The marker of the block of thinking which the model is in, or was in last.
    /// </summary>
    private ThinkingMarker? marker;

    /// <summary>
    /// Separates a whole message while it streams.
    /// </summary>
    /// <param name="message">The chunks of one message of the model, as the provider sends them.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The chunks without the thinking, cf. Separate.</returns>
    public static async IAsyncEnumerable<ContentStreamChunk> SeparateAsync(IAsyncEnumerable<ContentStreamChunk> message, [EnumeratorCancellation] CancellationToken token = default)
    {
        var separator = new InlineThinkingSeparator();
        await foreach (var chunk in message.WithCancellation(token))
            yield return separator.Separate(chunk);

        if (separator.Complete() is { } heldBack)
            yield return heldBack;
    }

    /// <summary>
    /// Separates one chunk of the message.
    /// </summary>
    /// <param name="chunk">The chunk as the provider sent it.</param>
    /// <returns>The very same chunk when all its text is answer, otherwise a copy with the answer alone, which says that the model reasoned when it did nothing else.</returns>
    public ContentStreamChunk Separate(ContentStreamChunk chunk)
    {
        if (chunk.Content.Length is 0 || this.part is Part.ANSWER && this.marker is not { AnswerEnds.Count: > 0 })
            return chunk;

        var text = this.held.Length is 0 ? chunk.Content : this.held.Append(chunk.Content).ToString();
        this.held.Clear();

        var answer = new StringBuilder();
        var thought = false;
        var position = 0;
        while (position < text.Length)
        {
            thought |= this.part is Part.THINKING;
            position = this.part switch
            {
                Part.BEFORE_ANSWER => this.SeparateBeforeAnswer(text, position, answer),
                Part.THINKING => this.SeparateThinking(text, position),
                _ => this.SeparateAnswer(text, position, answer)
            };

            thought |= this.part is Part.THINKING;
        }

        if (!thought && ReferenceEquals(text, chunk.Content) && answer.Length == text.Length)
            return chunk;

        return chunk with { Content = answer.ToString(), IsReasoning = chunk.IsReasoning || thought && answer.Length is 0 };
    }

    /// <summary>
    /// Ends the message.
    /// </summary>
    /// <returns>What was held back and turned out to be answer, or null when nothing was.</returns>
    public ContentStreamChunk? Complete()
    {
        if (this.held.Length is 0)
            return null;

        var rest = this.held.ToString();
        this.held.Clear();
        switch (this.part)
        {
            // The message ended while the model was still thinking, so there is no answer:
            case Part.THINKING:
                return null;

            // White space, or what only looked like the beginning of a marker. In front of an answer after thinking, the white space belongs to no one:
            case Part.BEFORE_ANSWER when this.marker is not null:
                rest = rest.TrimStart();
                break;

            // A token which ends the answer of gpt-oss, or what only looked like the beginning of one:
            case Part.ANSWER when this.marker is not null && this.marker.AnswerEnds.Contains(rest.Trim()):
                return null;
        }

        return rest.Length is 0 ? null : new ContentStreamChunk(rest, []);
    }

    /// <summary>
    /// Reads the beginning of the message, or what follows a block of thinking, up to where a block or the answer starts.
    /// </summary>
    /// <param name="text">The text of the chunk, together with what was held back before it.</param>
    /// <param name="position">Where to read on.</param>
    /// <param name="answer">The answer of the chunk, which gets the white space in front of an answer without thinking.</param>
    /// <returns>Where to read on.</returns>
    private int SeparateBeforeAnswer(string text, int position, StringBuilder answer)
    {
        var rest = text.AsSpan(position);
        var start = rest.TrimStart();
        var whiteSpace = rest[..^start.Length];
        if (start.IsEmpty || InlineThinking.MayBecomeOpening(start))
        {
            this.held.Append(rest);
            return text.Length;
        }

        if (InlineThinking.OpenedBy(start) is { } opened)
        {
            this.marker = opened;
            this.part = Part.THINKING;
            return position + whiteSpace.Length + opened.Open.Length;
        }

        // The white space in front of an answer after thinking belongs to no one:
        this.part = Part.ANSWER;
        if (this.marker is null)
            answer.Append(whiteSpace);

        return position + whiteSpace.Length;
    }

    /// <summary>
    /// Reads a block of thinking up to its closing marker, and drops it.
    /// </summary>
    /// <param name="text">The text of the chunk, together with what was held back before it.</param>
    /// <param name="position">Where to read on.</param>
    /// <returns>Where to read on.</returns>
    private int SeparateThinking(string text, int position)
    {
        var close = this.marker!.Close;
        var closeIndex = text.IndexOf(close, position, StringComparison.Ordinal);
        if (closeIndex >= 0)
        {
            this.part = Part.BEFORE_ANSWER;
            return closeIndex + close.Length;
        }

        // Only what may be the beginning of the closing marker waits for the next chunk:
        var kept = Math.Min(text.Length - position, close.Length - 1);
        this.held.Append(text.AsSpan(text.Length - kept));
        return text.Length;
    }

    /// <summary>
    /// Reads the answer up to the end of the chunk.
    /// </summary>
    /// <param name="text">The text of the chunk, together with what was held back before it.</param>
    /// <param name="position">Where to read on.</param>
    /// <param name="answer">The answer of the chunk.</param>
    /// <returns>The end of the text.</returns>
    private int SeparateAnswer(string text, int position, StringBuilder answer)
    {
        var heldFrom = this.marker is { AnswerEnds.Count: > 0 } ? StartOfPossibleAnswerEnd(text, position, this.marker.AnswerEnds) : text.Length;
        answer.Append(text.AsSpan(position, heldFrom - position));
        this.held.Append(text.AsSpan(heldFrom));
        return text.Length;
    }

    /// <summary>
    /// Where a token may start at the end of the text which ends the answer of the kind of model.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="position">Where the answer in the text starts.</param>
    /// <param name="answerEnds">The tokens with which the kind of model ends its answer.</param>
    /// <returns>The position of that token, or the end of the text when it ends with no beginning of one.</returns>
    private static int StartOfPossibleAnswerEnd(string text, int position, IReadOnlyList<string> answerEnds)
    {
        var tokenStart = text.LastIndexOf('<');
        if (tokenStart < position)
            return text.Length;

        var tail = text.AsSpan(tokenStart).TrimEnd();
        foreach (var token in answerEnds)
        {
            if (token.AsSpan().StartsWith(tail, StringComparison.Ordinal))
                return tokenStart;
        }

        return text.Length;
    }

    /// <summary>
    /// The parts of a message.
    /// </summary>
    private enum Part
    {
        /// <summary>
        /// The beginning of the message, or what follows a block of thinking, where another one may start.
        /// </summary>
        BEFORE_ANSWER,

        /// <summary>
        /// A block of thinking.
        /// </summary>
        THINKING,

        /// <summary>
        /// The answer, which may hold anything, even a marker.
        /// </summary>
        ANSWER
    }
}