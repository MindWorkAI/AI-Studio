using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Takes tool results as it is told to, and keeps what it was offered.
/// </summary>
/// <param name="offload">What becomes of a result.</param>
internal sealed class ScriptedOffloader(Func<OffloadableToolResult, OffloadedToolResult?> offload) : IToolResultOffloader
{
    public const string ID = "m-1";

    public const string READING_HINT = "Read more of it with `read_material`.";

    /// <summary>
    /// Takes every result above a number of characters, and shows that many.
    /// </summary>
    /// <param name="maxCharacters">How many characters the model reads at most.</param>
    public ScriptedOffloader(int maxCharacters) : this(result => result.Content.Length > maxCharacters ? new(ID, maxCharacters, READING_HINT) : null)
    {
    }

    /// <summary>
    /// The results, in the order the loop offered them.
    /// </summary>
    public List<OffloadableToolResult> Offered { get; } = [];

    /// <inheritdoc />
    public Task<OffloadedToolResult?> OffloadAsync(OffloadableToolResult result, CancellationToken token)
    {
        this.Offered.Add(result);
        return Task.FromResult(offload(result));
    }
}