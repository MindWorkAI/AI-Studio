namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A publication as a model may read it: filtered for prompt injections and shortened, see PublicationFilter.
/// </summary>
/// <param name="Publication">The publication. It names only the first authors of a long list.</param>
/// <param name="AuthorCount">How many authors the publication has in all.</param>
internal sealed record FilteredPublication(Publication Publication, int AuthorCount)
{
    /// <summary>
    /// Names the publication in the sources of an answer.
    /// </summary>
    public Source ToSource() => new(this.Publication.Title.Length > 0 ? this.Publication.Title : this.Publication.Address, this.Publication.Address, SourceOrigin.TOOL);
}