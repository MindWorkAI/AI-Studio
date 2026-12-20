namespace AIStudio.Settings.DataModel;

/// <summary>
/// What an export does with a place of a Word template which the AI did not fill, e.g., because the content says
/// nothing about it.
/// </summary>
public enum UnfilledFieldsBehavior
{
    /// <summary>
    /// The place becomes empty, as it is before somebody fills in the template.
    /// </summary>
    CLEAR,

    /// <summary>
    /// The place keeps the sample text of the template.
    /// </summary>
    KEEP_SAMPLE,

    /// <summary>
    /// The place keeps the sample text of the template, marked in yellow, so that nobody overlooks it.
    /// </summary>
    HIGHLIGHT_SAMPLE,
}