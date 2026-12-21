using System.Text.Json.Serialization;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// What a model writes into one slot of a Word template.
/// </summary>
public sealed record FilledSlotAnswer
{
    /// <summary>
    /// The ID of the slot, e.g., "S3".
    /// </summary>
    public string? Slot { get; set; }

    /// <summary>
    /// The value: text, a date as YYYY-MM-DD, an entry of the list, or true or false for a check box; a model may
    /// write a check or a number without quotes, too.
    /// </summary>
    [JsonConverter(typeof(ModelAnswerTextConverter))]
    public string? Value { get; set; }

    /// <summary>
    /// The IDs of the blocks of the content, e.g., "C2", for a slot which takes the content itself.
    /// </summary>
    public List<string>? Blocks { get; set; }
}