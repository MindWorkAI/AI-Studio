using System.Text.Json.Serialization;

using AIStudio.AIOperations.DocumentStructureAnalysis;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// A slot of a Word template which a model may fill, as it reads it in the prompt: what the analysis found out
/// about it, together with what the outline knows.
/// </summary>
/// <remarks>
/// The texts come from the template and are filtered for prompt injections before. A property without a value is
/// left out of the JSON.
/// </remarks>
public sealed record FillableSlotPrompt
{
    /// <summary>
    /// The ID of the slot, e.g., "S3".
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// What the slot holds, e.g., "date of the letter".
    /// </summary>
    public string Meaning { get; set; } = string.Empty;

    /// <summary>
    /// What kind of value the slot takes.
    /// </summary>
    public DocumentValueType ValueType { get; set; } = DocumentValueType.TEXT;

    /// <summary>
    /// The texts which label the slot, nearest first; null for none.
    /// </summary>
    public List<string>? Labels { get; set; }

    /// <summary>
    /// The text the slot shows in the template; null when it is empty.
    /// </summary>
    public string? Sample { get; set; }

    /// <summary>
    /// What else the template states about the slot, e.g., its help text; null for nothing.
    /// </summary>
    public string? Hint { get; set; }

    /// <summary>
    /// The entries of its list; null when it offers none.
    /// </summary>
    public List<string>? Choices { get; set; }

    /// <summary>
    /// How many characters the slot takes at most; null when the template sets no limit.
    /// </summary>
    public int? MaxLength { get; set; }

    /// <summary>
    /// How many lines the slot has; null for one line.
    /// </summary>
    public int? Lines { get; set; }

    /// <summary>
    /// Whether the slot takes no more lines than it has.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasFixedLines { get; set; }
}