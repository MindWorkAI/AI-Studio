namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the test of a service showed for one of its parts.
/// </summary>
public sealed record ToolBackendCheck
{
    public ToolBackendPart Part { get; set; }

    /// <summary>
    /// The host name of the server which answers for this part, so that an IT department knows what to allow.
    /// </summary>
    public string Server { get; set; } = string.Empty;

    public ToolBackendCheckOutcome Outcome { get; set; }
}