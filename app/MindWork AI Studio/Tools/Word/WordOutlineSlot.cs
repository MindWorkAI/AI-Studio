using System.Text.Json.Serialization;

namespace AIStudio.Tools.Word;

/// <summary>
/// A place of a Word template which an export may fill, as a model reads it in the outline of the template.
/// </summary>
/// <remarks>
/// The texts come from the template, so they are filtered for prompt injections before a model reads them.
/// A property without a value is left out of the JSON.
/// </remarks>
public sealed record WordOutlineSlot
{
    /// <summary>
    /// The ID of the slot, e.g., "S3", in the order in which the template states the slots.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// How the template marks the place.
    /// </summary>
    public WordSlotKind Kind { get; set; }

    /// <summary>
    /// What kind of value the place takes, e.g., "text", "date", "dropdown", "checkbox", or the field, e.g., "DOCPROPERTY".
    /// </summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>
    /// Where the place is, e.g., "body, first page, frame" or "header of the first page, text box".
    /// </summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// The name of the paragraph style of the place, as Word names it; null for the default style.
    /// </summary>
    public string? Style { get; set; }

    /// <summary>
    /// The text the place shows in the template, shortened; null when it is empty.
    /// </summary>
    public string? Sample { get; set; }

    /// <summary>
    /// The name the template gives the place, e.g., of the bookmark, the form field, the content control, or the property; null for none.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// What else the template states about the place, e.g., the help text of a form field or the format of a date; null for nothing.
    /// </summary>
    public string? Hint { get; set; }

    /// <summary>
    /// The entries of a list to choose from; null when the place offers none.
    /// </summary>
    public List<string>? Choices { get; set; }

    /// <summary>
    /// How many characters the place takes at most; null when the template sets no limit.
    /// </summary>
    public int? MaxLength { get; set; }

    /// <summary>
    /// How many lines the place has, e.g., a frame of several paragraphs; null for one line.
    /// </summary>
    public int? Lines { get; set; }

    /// <summary>
    /// Whether the place takes no more lines than it has, e.g., a frame of a fixed height, which cuts off what does not fit.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasFixedLines { get; set; }

    /// <summary>
    /// The texts which label the place, nearest first, e.g., a text box right above a frame or the cell left of a cell; null for none.
    /// </summary>
    public List<string>? Labels { get; set; }

    /// <summary>
    /// The ID of the block of the body which holds the place, e.g., "B4", also of one which the outline leaves out, see
    /// WordTemplateOutline.OmittedBlocks; null for a place outside the body, e.g., in a header.
    /// </summary>
    public string? Block { get; set; }

    /// <summary>
    /// How many fields elsewhere in the template repeat the value of this place, e.g., in the headers of the following pages; null for none.
    /// </summary>
    public int? RepeatedBy { get; set; }

    /// <summary>
    /// Whether a placeholder is all the visible text of its paragraph; false for any other place.
    /// </summary>
    /// <remarks>
    /// Only AI Studio needs it, to tell where a placeholder can take blocks of the content, so no model reads it.
    /// </remarks>
    [JsonIgnore]
    public bool IsAlone { get; set; }

    /// <summary>
    /// Whether the place lies in a text box.
    /// </summary>
    [JsonIgnore]
    public bool IsInTextBox { get; set; }

    /// <summary>
    /// Whether the place lies in a footnote or an endnote.
    /// </summary>
    [JsonIgnore]
    public bool IsInNote { get; set; }

    /// <summary>
    /// Whether the place lies in a row of a table within a content control, e.g., one of Word's repeating sections.
    /// </summary>
    [JsonIgnore]
    public bool IsInRowControl { get; set; }

    /// <summary>
    /// The number of the row, starting with 1, of a table of the body which is no part of another table, also for a
    /// place in a table within that row; null anywhere else.
    /// </summary>
    /// <remarks>
    /// Only AI Studio needs it, to tell the rows which repeat for each entry of a collection of placeholders, and the
    /// placeholders which would repeat with them.
    /// </remarks>
    [JsonIgnore]
    public int? TableRow { get; set; }

    /// <summary>
    /// Whether the place lies in a table within another table.
    /// </summary>
    [JsonIgnore]
    public bool IsInInnerTable { get; set; }
}