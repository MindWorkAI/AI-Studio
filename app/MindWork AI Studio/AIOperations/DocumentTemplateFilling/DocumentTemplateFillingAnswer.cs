namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// What a model writes when it fills a Word template.
/// </summary>
/// <remarks>
/// Every value may be missing from the answer, and the kinds stay text, so that DocumentTemplateFillingChecker can
/// say what the model got wrong instead of failing on the first unknown word. A list may hold null, whatever its type
/// says, which the checker refuses.
/// </remarks>
public sealed record DocumentTemplateFillingAnswer
{
    /// <summary>
    /// The values of the slots.
    /// </summary>
    public List<FilledSlotAnswer>? Values { get; set; }

    /// <summary>
    /// The content of the regions.
    /// </summary>
    public List<FilledRegionAnswer>? Regions { get; set; }

    /// <summary>
    /// The blocks of the content which go nowhere, each with its reason.
    /// </summary>
    public List<OmittedBlockAnswer>? Omitted { get; set; }

    /// <summary>
    /// The blocks which the model wrote anew so that the content fits the template, each taking the place of blocks of the content.
    /// </summary>
    public List<RewrittenBlockAnswer>? Rewritten { get; set; }

    /// <summary>
    /// The entries of the rows of a prepared template which repeat for each entry, e.g., its agenda items.
    /// </summary>
    public List<FilledCollectionAnswer?>? Collections { get; set; }
}