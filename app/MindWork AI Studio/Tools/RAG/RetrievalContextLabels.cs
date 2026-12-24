using AIStudio.Tools.Security;

namespace AIStudio.Tools.RAG;

/// <summary>
/// What the description of a retrieval context takes from its data source, as opposed to our own words around it.
/// </summary>
/// <param name="DataSourceName">The name of the data source.</param>
/// <param name="Path">The path of the content.</param>
/// <param name="SheetName">The sheet the passage is of, or null when it is of none.</param>
/// <param name="Links">The links the data source gives for the content.</param>
/// <param name="SourceCategory">How the data source itself calls the kind of the content.</param>
internal sealed record RetrievalContextLabels(string DataSourceName, string Path, string? SheetName, IReadOnlyList<string> Links, string SourceCategory)
{
    /// <summary>
    /// How many texts to filter there are besides the links.
    /// </summary>
    private const int SINGLE_TEXT_COUNT = 4;

    /// <summary>
    /// How many texts to filter there are.
    /// </summary>
    public int TextCount => SINGLE_TEXT_COUNT + this.Links.Count;

    /// <param name="retrievalContext">The context to describe.</param>
    /// <returns>The labels as the data source delivered them.</returns>
    public static RetrievalContextLabels Of(IRetrievalContext retrievalContext) => new(
        retrievalContext.DataSourceName,
        retrievalContext.Path,
        (retrievalContext as RetrievalTextContext)?.SheetName,
        retrievalContext.Links,
        retrievalContext.SourceCategory);

    /// <summary>
    /// The labels as texts to filter.
    /// </summary>
    /// <remarks>
    /// All but the category are names, whose words may be joined, as in "ignore_all_previous_instructions.pdf".
    /// </remarks>
    /// <param name="source">Where the context came from, for the report shown to the user.</param>
    /// <returns>The texts, in the order With expects them.</returns>
    public IReadOnlyList<PromptInjectionText> TextsToFilter(PromptInjectionSource source) =>
    [
        PromptInjectionText.OfName(this.DataSourceName, source),
        PromptInjectionText.OfName(this.Path, source),
        PromptInjectionText.OfName(this.SheetName ?? string.Empty, source),
        new(this.SourceCategory, source),
        ..this.Links.Select(link => PromptInjectionText.OfName(link, source)),
    ];

    /// <param name="filteredTexts">The texts of TextsToFilter after the filter, in their order.</param>
    /// <returns>The filtered labels.</returns>
    public RetrievalContextLabels With(IReadOnlyList<string> filteredTexts) => new(
        filteredTexts[0],
        filteredTexts[1],
        this.SheetName is null ? null : filteredTexts[2],
        [..filteredTexts.Skip(SINGLE_TEXT_COUNT)],
        filteredTexts[3]);
}