using AIStudio.Chat;
using AIStudio.Tools.RAG;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// A material which is about to be stored, see AgentMaterialStore.AddAsync.
/// </summary>
/// <remarks>
/// Every text of it has passed the prompt injection filter already, since whoever reads the material relies on that.
/// </remarks>
/// <param name="Kind">What the material is.</param>
/// <param name="Title">What it is called, in a few words.</param>
/// <param name="Text">The text.</param>
/// <param name="Restrictions">What the material demands of everybody who reads it. At least what the run which wrote it demands.</param>
public sealed record NewAgentMaterial(AgentMaterialKind Kind, string Title, string Text, ChatRestrictions Restrictions)
{
    /// <summary>
    /// What the material is about, in one or two sentences.
    /// </summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>
    /// The ID of the tool which returned the material, or null when a run wrote it.
    /// </summary>
    public string? ToolId { get; init; }

    /// <summary>
    /// The number of the run which stores the material, or null when AI Studio does.
    /// </summary>
    public int? RunId { get; init; }

    /// <summary>
    /// The number of the step of the plan the run works on, or null.
    /// </summary>
    public int? StepId { get; init; }

    /// <summary>
    /// The sources which the text comes from.
    /// </summary>
    public IReadOnlyList<Source> Sources { get; init; } = [];

    /// <summary>
    /// The passages of the sources, as they stand in the text.
    /// </summary>
    public IReadOnlyList<SourcePassage> Passages { get; init; } = [];

    /// <summary>
    /// The web addresses a tool returned with the text, as request keys. Never any which a model wrote.
    /// </summary>
    public IReadOnlyCollection<string> WebAddressesFromTools { get; init; } = [];
}