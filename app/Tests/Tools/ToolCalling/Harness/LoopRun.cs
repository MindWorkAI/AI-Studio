using AIStudio.Chat;
using AIStudio.Provider;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// What one run of the tool calling loop left behind.
/// </summary>
/// <param name="Model">The model, with the requests and the tool results.</param>
/// <param name="Answer">The message of the answer, with the traces of the tool calls.</param>
/// <param name="Chunks">What the loop passed on, in the order it did.</param>
internal sealed record LoopRun(ScriptedModel Model, ContentText Answer, IReadOnlyList<ContentStreamChunk> Chunks)
{
    /// <summary>
    /// The text the user reads in the end.
    /// </summary>
    public string Text
    {
        get
        {
            var shown = new ContentText();
            foreach (var chunk in this.Chunks)
                shown.ApplyStreamChunk(chunk, "test-model", 1);

            return shown.Text;
        }
    }

    /// <summary>
    /// Whether the last words are a notice in place of an answer.
    /// </summary>
    public bool EndsWithoutAnswer => this.Chunks.Any(chunk => chunk.EndsWithoutAnswer);
}