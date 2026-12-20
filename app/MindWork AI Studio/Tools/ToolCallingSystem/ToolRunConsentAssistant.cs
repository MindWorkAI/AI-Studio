namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// An assistant which asks once, before it works in the background, whether its tools may run, see ToolRunConsentAssistants.
/// </summary>
/// <param name="Component">The assistant.</param>
/// <param name="MayRunWithoutTools">Whether its work still makes sense without the tools, see ToolRunConsentOptions.MayRunWithoutTools.</param>
public sealed record ToolRunConsentAssistant(Components Component, bool MayRunWithoutTools)
{
    /// <summary>
    /// How the assistant asks, before the caller adds what only it knows, such as an explanation.
    /// </summary>
    public ToolRunConsentOptions Options => new() { MayRunWithoutTools = this.MayRunWithoutTools };
}