using AIStudio.Tools.RAG;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Provider;

/// <summary>
/// A chunk of content from a content stream, along with its associated sources.
/// </summary>
/// <remarks>
/// The usage rides along on the chunk rather than being reported next to the stream, because a
/// provider states it as one more line of that same stream. It is unknown on every chunk but the
/// one which carries it, and unknown on all of them at the providers which report nothing.
/// </remarks>
/// <param name="Content">The text content of the chunk.</param>
/// <param name="Sources">The list of sources associated with the chunk.</param>
/// <param name="Usage">What the provider said the request cost, where it said anything.</param>
public sealed record ContentStreamChunk(string Content, IList<ISource> Sources, TokenUsage Usage = default)
{
    /// <summary>
    /// The passages of the sources, as the model received them from a tool.
    /// </summary>
    /// <remarks>
    /// They travel with the sources they belong to, the way the tools hand both over at the end
    /// of their conversation, cf. ToolCallingLoop. A provider's own stream brings none.
    /// </remarks>
    public IReadOnlyList<SourcePassage> Passages { get; init; } = [];

    /// <summary>
    /// What the model thought on the way to its answer, as far as the provider streams it.
    /// </summary>
    /// <remarks>
    /// Apart from the content on purpose: the thoughts never become part of the text of the answer, which
    /// is what gets copied, exported, and sent with the next request. For now, they only tell that and
    /// when the model thinks, see ContentText.ThinkingSteps; nothing of them is shown or kept. A provider
    /// which keeps the thoughts to continue a tool call keeps its own copy for that, unchanged.
    /// </remarks>
    public string Reasoning { get; init; } = string.Empty;

    /// <summary>
    /// Whether this part of the stream belongs to the thinking of the model, also without any text of
    /// it: where a block of thoughts opens or closes, or where the provider keeps the thoughts to
    /// itself. The answer can then still show that, and how long, the model thought.
    /// </summary>
    public bool IsThinking { get; init; }

    /// <summary>
    /// How the answer ended, on the last chunk of an answer which stopped before the model finished it.
    /// </summary>
    /// <remarks>
    /// Complete on every other chunk. The answer keeps it, see ContentText.End, so that it still says
    /// why it is incomplete when the message about it is long gone. An answer the user stopped never
    /// carries it: the user knows why that one is incomplete.
    /// </remarks>
    public ToolCallingRoundEnd End { get; init; } = ToolCallingRoundEnd.COMPLETE;

    /// <summary>
    /// Whether this chunk says nothing but that the model thinks: no text, no sources, no usage, no early end.
    /// </summary>
    /// <remarks>
    /// Of a run of such chunks, only the first one needs to go out: the answer takes from it when the
    /// thinking began, and its end from whatever comes next, see ContentText.ThinkingSteps. Most servers
    /// send the thoughts one token at a time, and passing each on would render the chat once per token.
    /// </remarks>
    public bool IsOnlyThinking => this.Content.Length is 0
                                  && this.Sources.Count is 0
                                  && this.Passages.Count is 0
                                  && !this.Usage.IsKnown
                                  && this.End is ToolCallingRoundEnd.COMPLETE
                                  && (!string.IsNullOrWhiteSpace(this.Reasoning) || this.IsThinking);

    /// <summary>
    /// Implicit conversion to string.
    /// </summary>
    /// <param name="chunk">The content stream chunk.</param>
    /// <returns>The text content of the chunk.</returns>
    public static implicit operator string(ContentStreamChunk chunk) => chunk.Content;
}