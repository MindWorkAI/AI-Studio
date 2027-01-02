using System.Text.Json.Serialization;

using AIStudio.Chat;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// Something a run of the agent team read or wrote which is too long to stay in the context of a model: everything but its text.
/// </summary>
/// <remarks>
/// The text, and the passages of the sources in it, lie in files of their own, see AgentMaterialStore, so that a list of
/// all materials stays cheap.<br/><br/>
///
/// Whoever reads the material takes over what it brings along, as if the tool behind it had just run: the restrictions,
/// the sources, and the web addresses. Everything in it passed the prompt injection filter before it was stored.
/// </remarks>
public sealed class AgentMaterial
{
    /// <summary>
    /// The ID under which the models find the material, e.g., m1. It is the name of the files, so they do not repeat it.
    /// </summary>
    [JsonIgnore]
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// What the material is.
    /// </summary>
    public AgentMaterialKind Kind { get; set; }

    /// <summary>
    /// What the material is called, in a few words.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// What the material is about, in one or two sentences, so that a model can tell whether it is worth reading.
    /// </summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the tool which returned the material, or null when a run wrote it.
    /// </summary>
    public string? ToolId { get; set; }

    /// <summary>
    /// The number of the run which stored the material, or null when AI Studio did.
    /// </summary>
    public int? RunId { get; set; }

    /// <summary>
    /// The number of the step of the plan the run worked on, or null.
    /// </summary>
    public int? StepId { get; set; }

    /// <summary>
    /// When the material was stored.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// How many characters the text has.
    /// </summary>
    public int CharacterCount { get; set; }

    /// <summary>
    /// How many pages the text has, see AgentMaterialStore.PAGE_SIZE.
    /// </summary>
    [JsonIgnore]
    public int PageCount => Math.Max(1, (this.CharacterCount + AgentMaterialStore.PAGE_SIZE - 1) / AgentMaterialStore.PAGE_SIZE);

    /// <summary>
    /// What the material demands of everybody who reads it.
    /// </summary>
    /// <remarks>
    /// Nobody gets a material whose file says nothing about this: it might hold anything.
    /// </remarks>
    [JsonRequired]
    public ChatRestrictions Restrictions { get; set; } = ChatRestrictions.NONE;

    /// <summary>
    /// The sources which the text comes from.
    /// </summary>
    public List<Source> Sources { get; set; } = [];

    /// <summary>
    /// How many passages of the sources are in the text. They lie in a file of their own.
    /// </summary>
    public int PassageCount { get; set; }

    /// <summary>
    /// The web addresses a tool returned with the text, as request keys, see ToolCallOutcome.ReturnedWebAddresses.
    /// </summary>
    /// <remarks>
    /// Only they count as given to whoever reads the material. Any other address in the text may be one which a model wrote.
    /// </remarks>
    public List<string> WebAddressesFromTools { get; set; } = [];
}