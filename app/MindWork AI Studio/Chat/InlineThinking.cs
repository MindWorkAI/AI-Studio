namespace AIStudio.Chat;

/// <summary>
/// Finds the thinking which a model writes into the text of its answer, between the markers of its kind.
/// </summary>
/// <remarks>
/// A server which separates the thinking, e.g., into reasoning_content, leaves none of these markers in the
/// answer. One which does not, such as vLLM without a reasoning parser, passes them on as text. DeepSeek, Qwen,
/// GLM, Kimi K2, Nemotron, and MiniMax write &lt;think&gt;, the models of Mistral since Magistral [THINK],
/// Command A of Cohere its own markers, older versions of Kimi ◁think▷, Gemma 4 a channel named thought, and
/// gpt-oss the channels of its Harmony format.<br/><br/>
/// Thinking counts only at the beginning of a message of the model, where one or several blocks may stand.
/// Thinking in the middle of an answer, or in plain text, as Granite 3.2 writes it, cannot be told apart from an
/// answer which merely mentions it.<br/><br/>
/// While an answer streams, InlineThinkingSeparator takes the thinking out of every message, so that it never
/// reaches the text of the answer. FindAnswer looks at a text which is complete, such as an answer stored before.
/// </remarks>
public static class InlineThinking
{
    private const string THINK_OPEN = "<think>";
    private const string THINK_CLOSE = "</think>";
    private const string HARMONY_ANALYSIS = "<|channel|>analysis<|message|>";
    private const string HARMONY_FINAL = "<|channel|>final<|message|>";

    /// <summary>
    /// The tokens with which the Harmony format ends a message.
    /// </summary>
    private static readonly IReadOnlyList<string> HARMONY_END_TOKENS = ["<|return|>", "<|end|>"];

    /// <summary>
    /// The markers of all kinds of models, cf. the remarks of this class.
    /// </summary>
    /// <remarks>
    /// gpt-oss thinks in the channel analysis and answers in the channel final. Everything between both, such as a
    /// second analysis, belongs to its thinking, and a server may leave the start of its message in front of it.
    /// </remarks>
    private static readonly ThinkingMarker[] MARKERS =
    [
        new(THINK_OPEN, THINK_CLOSE, []),
        new("[THINK]", "[/THINK]", []),
        new("<|START_THINKING|>", "<|END_THINKING|>", []),
        new("◁think▷", "◁/think▷", []),
        new("<|channel>thought", "<channel|>", []),
        new(HARMONY_ANALYSIS, HARMONY_FINAL, HARMONY_END_TOKENS),
        new("<|start|>assistant" + HARMONY_ANALYSIS, HARMONY_FINAL, HARMONY_END_TOKENS)
    ];

    /// <summary>
    /// The marker whose opening a text starts with.
    /// </summary>
    /// <param name="text">The text, from where a message of the model or a block of its thinking may start.</param>
    /// <returns>The marker, or null when the text starts with none.</returns>
    public static ThinkingMarker? OpenedBy(ReadOnlySpan<char> text)
    {
        foreach (var marker in MARKERS)
        {
            if (text.StartsWith(marker.Open, StringComparison.Ordinal))
                return marker;
        }

        return null;
    }

    /// <summary>
    /// Whether a text may still grow into the opening of a marker, so that whoever streams it has to wait for more.
    /// </summary>
    /// <param name="text">The text, from where a message of the model or a block of its thinking may start.</param>
    /// <returns>True, when the text is the beginning of the opening of a marker, without being all of it.</returns>
    public static bool MayBecomeOpening(ReadOnlySpan<char> text)
    {
        foreach (var marker in MARKERS)
        {
            if (text.Length < marker.Open.Length && marker.Open.AsSpan().StartsWith(text, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Where the answer stands in a complete text which a model may open with its thinking.
    /// </summary>
    /// <remarks>
    /// Besides the blocks at the beginning, a closing &lt;/think&gt; on a line of its own ends the thinking when no
    /// &lt;think&gt; stands anywhere before it: since Qwen 3.5, the opening marker is part of the prompt, and only
    /// the closing one appears in the answer. The last such marker counts, since the text of an answer may hold
    /// several messages of the model, one per round of tool calls.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <returns>Range.All for a text without thinking, the range of the answer behind the thinking otherwise, and null while the thinking is still open.</returns>
    public static Range? FindAnswer(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Range.All;

        var span = text.AsSpan();
        var answerStart = 0;
        ThinkingMarker? lastMarker = null;
        while (true)
        {
            var blockStart = answerStart + CountLeadingWhiteSpace(span[answerStart..]);
            if (OpenedBy(span[blockStart..]) is not { } marker)
                break;

            var thinkingStart = blockStart + marker.Open.Length;
            var closeIndex = span[thinkingStart..].IndexOf(marker.Close, StringComparison.Ordinal);
            if (closeIndex < 0)
                return null;

            answerStart = thinkingStart + closeIndex + marker.Close.Length;
            lastMarker = marker;
        }

        if (lastMarker is not null)
            return new Range(answerStart, AnswerEnd(span, answerStart, lastMarker.AnswerEnds));

        return FindOrphanClose(span) is { } orphanClose ? new Range(orphanClose + THINK_CLOSE.Length, text.Length) : Range.All;
    }

    /// <summary>
    /// How many characters of white space a text starts with.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of those characters.</returns>
    private static int CountLeadingWhiteSpace(ReadOnlySpan<char> text) => text.Length - text.TrimStart().Length;

    /// <summary>
    /// Where the answer ends, in front of the tokens with which the kind of model ends it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="answerStart">Where the answer starts.</param>
    /// <param name="answerEnds">The tokens with which the kind of model ends its answer.</param>
    /// <returns>The end of the text when the answer ends with none of the tokens, otherwise the position of the first of them.</returns>
    private static int AnswerEnd(ReadOnlySpan<char> text, int answerStart, IReadOnlyList<string> answerEnds)
    {
        var end = text.Length;
        var removedToken = true;
        while (removedToken)
        {
            removedToken = false;
            var answer = text[answerStart..end].TrimEnd();
            foreach (var token in answerEnds)
            {
                if (!answer.EndsWith(token, StringComparison.Ordinal))
                    continue;

                end = answerStart + answer.Length - token.Length;
                removedToken = true;
                break;
            }
        }

        return end;
    }

    /// <summary>
    /// Finds the last closing &lt;/think&gt; which stands on a line of its own.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Its position, or null when there is none, or when an opening &lt;think&gt; stands before it, as in an answer which explains these markers.</returns>
    private static int? FindOrphanClose(ReadOnlySpan<char> text)
    {
        var closeIndex = text.LastIndexOf(THINK_CLOSE, StringComparison.Ordinal);
        while (closeIndex >= 0 && !StandsOnLineOfItsOwn(text, closeIndex, THINK_CLOSE.Length))
            closeIndex = text[..closeIndex].LastIndexOf(THINK_CLOSE, StringComparison.Ordinal);

        if (closeIndex < 0 || text[..closeIndex].Contains(THINK_OPEN, StringComparison.Ordinal))
            return null;

        return closeIndex;
    }

    /// <summary>
    /// Whether a part of a text stands on a line of its own, with nothing but white space beside it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">Where the part starts.</param>
    /// <param name="length">How long the part is.</param>
    /// <returns>True, when the line holds nothing else.</returns>
    private static bool StandsOnLineOfItsOwn(ReadOnlySpan<char> text, int index, int length)
    {
        var before = text[..index];
        if (!before[(before.LastIndexOf('\n') + 1)..].IsWhiteSpace())
            return false;

        var after = text[(index + length)..];
        var lineEnd = after.IndexOf('\n');
        return (lineEnd < 0 ? after : after[..lineEnd]).IsWhiteSpace();
    }
}