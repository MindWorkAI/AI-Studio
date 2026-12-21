namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// How a run whose tool calls nobody sees asks for consent, see ToolRunConsentService.
/// </summary>
public sealed record ToolRunConsentOptions
{
    /// <summary>
    /// What the caller adds to the explanation of the dialog, e.g., which details the requests leave out; empty for nothing.
    /// </summary>
    public string Explanation { get; init; } = string.Empty;

    /// <summary>
    /// Whether the run still makes sense without the tools, so that the user may start it without them.
    /// </summary>
    /// <remarks>
    /// False for a run which exists for its tools, such as a web research: it does not start without them.
    /// </remarks>
    public bool MayRunWithoutTools { get; init; } = true;

    /// <summary>
    /// Whether the user may stop the run from starting at all.
    /// </summary>
    /// <remarks>
    /// False where the request is already on its way, such as a hidden answer of an assistant: the dialog then offers
    /// only to allow the tools or to go on without them, and closing it means the latter.
    /// </remarks>
    public bool MayCancel { get; init; } = true;
}