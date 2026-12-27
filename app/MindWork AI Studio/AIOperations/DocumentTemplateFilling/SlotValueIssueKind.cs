namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// Why a value does not fit its slot in a Word template.
/// </summary>
public enum SlotValueIssueKind
{
    /// <summary>
    /// The value of a check box is neither true nor false.
    /// </summary>
    NEITHER_TRUE_NOR_FALSE,

    /// <summary>
    /// The value is no date of the form YYYY-MM-DD.
    /// </summary>
    NO_DATE,

    /// <summary>
    /// The value is no time of the form HH:mm.
    /// </summary>
    NO_TIME,

    /// <summary>
    /// The value should be a number, but holds no digit.
    /// </summary>
    NO_NUMBER,

    /// <summary>
    /// The slot takes only what its list offers, and the value is none of it.
    /// </summary>
    NOT_IN_LIST,

    /// <summary>
    /// The value has more characters than the slot takes.
    /// </summary>
    TOO_LONG,

    /// <summary>
    /// The value has more lines than the slot has room for.
    /// </summary>
    TOO_MANY_LINES,
}