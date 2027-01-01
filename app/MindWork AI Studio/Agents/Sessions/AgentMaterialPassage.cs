using System.Text.Json.Serialization;

using AIStudio.Tools.RAG;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// A passage of a source in the text of a material, and where it is.
/// </summary>
/// <remarks>
/// A model reads a material page by page, and its answer lists only the passages which the model received.
/// </remarks>
public sealed class AgentMaterialPassage
{
    /// <summary>
    /// Where the passage starts in the text, counted in characters from 0, or null when it was not found there.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Start { get; set; }

    /// <summary>
    /// Where the passage ends in the text: the position after its last character, or null when it was not found there.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? End { get; set; }

    /// <summary>
    /// The passage.
    /// </summary>
    public SourcePassage Passage { get; set; } = new();

    /// <summary>
    /// Whether somebody who reads a part of the text receives the passage.
    /// </summary>
    /// <remarks>
    /// One which was not found in the text counts as received with every part: naming a passage too often does less harm than
    /// leaving out one which an answer rests on.
    /// </remarks>
    /// <param name="start">Where the part starts.</param>
    /// <param name="end">The position after the last character of the part.</param>
    /// <returns>True when the passage is in the part, at least partly.</returns>
    public bool IsWithin(int start, int end) => this.Start is not { } passageStart || this.End is not { } passageEnd || (passageStart < end && passageEnd > start);
}