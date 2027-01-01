using System.Text.Json.Serialization;

namespace AIStudio.Tools;

/// <summary>
/// Data model for a source used in the response.
/// </summary>
/// <param name="Title">The title of the source.</param>
/// <param name="URL">The URL of the source.</param>
public record Source(string Title, string URL, SourceOrigin Origin) : ISource
{
    //
    // The properties of the parameters, declared again to be settable. A derived record which passes a value of
    // its own to one of them, as the search results of Perplexity do with the origin, would otherwise lose it:
    // the source generation of System.Text.Json sets every init-only property while it creates the object, also
    // one missing in the JSON. Keep them in the order of the parameters, which is the order they get stored in:
    //
    public string Title { get; set; } = Title;
    public string URL { get; set; } = URL;
    public SourceOrigin Origin { get; set; } = Origin;

    /// <summary>
    /// What somebody needs to cite the source, or null for a source nobody described that way, such as a web page.
    /// </summary>
    /// <remarks>
    /// Versions of AI Studio which do not know it drop it when they store the chat, so the title and the address have to
    /// say enough without it. Only tools which filter their texts themselves may fill it: a derived record which is read
    /// from the answer of a provider overrides it and leaves it out of its JSON, as the search results of Perplexity do.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public virtual BibliographicReference? Reference { get; set; }
}