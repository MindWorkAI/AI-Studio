namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// What the caller of the tool calling loop wants to happen with the next request, see ToolCallingPolicy.BeforeRequestAsync.
/// </summary>
public sealed record ToolCallingRequestDecision
{
    /// <summary>
    /// The request goes out as it is.
    /// </summary>
    public static readonly ToolCallingRequestDecision CONTINUE = new();

    /// <summary>
    /// The run ends right away, without this request and without a notice in place of an answer.
    /// </summary>
    public static readonly ToolCallingRequestDecision STOP = new() { EndsRun = true };

    private ToolCallingRequestDecision()
    {
    }

    /// <summary>
    /// The request goes out as the last one of the run: the model may call no tool anymore.
    /// </summary>
    /// <param name="instruction">What the model is told for it. It takes the place of the text for a limit, should the run have reached one.</param>
    public static ToolCallingRequestDecision LastRound(string instruction)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction);
        return new() { LastRoundInstruction = instruction };
    }

    /// <summary>
    /// Whether the run ends without this request.
    /// </summary>
    public bool EndsRun { get; private init; }

    /// <summary>
    /// What the model is told for its last round, or null when this is not meant to be the last one.
    /// </summary>
    public string? LastRoundInstruction { get; private init; }
}