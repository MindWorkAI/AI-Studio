namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// The answer before a run whose tool calls nobody sees, see ToolRunConsentService.
/// </summary>
/// <param name="Outcome">What the user decided.</param>
/// <param name="ApprovedCollectionIds">The tool collections the user allowed, to put into ChatThread.RuntimeApprovedToolCollectionIds of every thread of the run.</param>
public sealed record ToolRunConsent(ToolRunConsentOutcome Outcome, IReadOnlySet<string> ApprovedCollectionIds)
{
    /// <summary>
    /// Nothing to decide, so the run starts as it is.
    /// </summary>
    public static readonly ToolRunConsent NOT_NEEDED = new(ToolRunConsentOutcome.NOT_NEEDED, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>
    /// The run starts, but calls which need confirmation do not run.
    /// </summary>
    public static readonly ToolRunConsent WITHOUT_TOOLS = new(ToolRunConsentOutcome.WITHOUT_TOOLS, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>
    /// The run does not start.
    /// </summary>
    public static readonly ToolRunConsent CANCELED = new(ToolRunConsentOutcome.CANCELED, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>
    /// Whether the run may start.
    /// </summary>
    public bool MayStart => this.Outcome is not ToolRunConsentOutcome.CANCELED;
}