using AIStudio.Chat.Charts;
using AIStudio.Tools.RAG;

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
    /// The charts whose anchors are in the content of this chunk, see ChatChartMarkdown.
    /// </summary>
    /// <remarks>
    /// They travel with their anchors, so that the answer never holds an anchor whose chart came
    /// later, or a chart whose anchor is missing. Whoever reads only the content gets the table of
    /// the data, which stands next to each anchor. A provider's own stream brings none; the tool
    /// calling loop sends them, cf. ToolCallingLoop.
    /// </remarks>
    public IReadOnlyList<ChatChart> Charts { get; init; } = [];

    /// <summary>
    /// Whether the model was reasoning when this chunk arrived.
    /// </summary>
    /// <remarks>
    /// The reasoning itself never travels with the chunk; nothing shows it. The chunk only says
    /// that it happens, so that the user reads why no text arrives yet. A provider which hides
    /// its reasoning inside think tags sets nothing here: that text arrives as content.
    /// </remarks>
    public bool IsReasoning { get; init; }

    /// <summary>
    /// Tells whether the model ended its turn without an answer, so that the content of the chunk is a notice of the
    /// app rather than a word of the model.
    /// </summary>
    /// <remarks>
    /// The tool calling loop says so when the model stays silent after its tools, cf. ToolCallingLoop. Whoever uses
    /// the answer as a result, such as an agent which stores it, asks this instead of reading the text.
    /// </remarks>
    public bool EndsWithoutAnswer { get; init; }

    /// <summary>
    /// Implicit conversion to string.
    /// </summary>
    /// <param name="chunk">The content stream chunk.</param>
    /// <returns>The text content of the chunk.</returns>
    public static implicit operator string(ContentStreamChunk chunk) => chunk.Content;
}