using System.Text.Json.Serialization;

namespace AIStudio.Provider.Perplexity;

/// <summary>
/// Data model for a search result.
/// </summary>
/// <param name="Title">The title of the search result.</param>
/// <param name="URL">The URL of the search result.</param>
public sealed record SearchResult(string Title, string URL) : Source(Title, URL, SourceOrigin.LLM)
{
    /// <inheritdoc />
    /// <remarks>
    /// Never read from the answer of Perplexity: nobody filters what stands there, and a field of the same name with other
    /// content would end the whole answer. A tool which knows the same address may still fill it, see
    /// SourceExtensions.MergeSources.
    /// </remarks>
    [JsonIgnore]
    public override BibliographicReference? Reference { get; set; }
}