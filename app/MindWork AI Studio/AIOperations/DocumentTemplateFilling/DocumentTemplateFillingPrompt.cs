namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// What a model learns about a Word template before it fills it: only the slots and regions it may fill.
/// </summary>
/// <remarks>
/// The model needs neither the blocks of the body nor the slots which stay as they are, so the prompt leaves them
/// out and stays short, also for small local models.
/// </remarks>
public sealed record DocumentTemplateFillingPrompt
{
    /// <summary>
    /// What kind of document the template is for, e.g., "letter".
    /// </summary>
    public string DocumentKind { get; set; } = string.Empty;

    /// <summary>
    /// The language of the template, e.g., "de-DE"; null when it is not known.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// The slots the model may fill.
    /// </summary>
    public List<FillableSlotPrompt> Slots { get; set; } = [];

    /// <summary>
    /// The regions which take the content.
    /// </summary>
    public List<FillableRegionPrompt> Regions { get; set; } = [];

    /// <summary>
    /// The rows of tables of a prepared template which repeat for each entry; null for any other template.
    /// </summary>
    public List<FillableCollectionPrompt>? Collections { get; set; }
}