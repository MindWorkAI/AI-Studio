namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A paper in the cache, with the forms in which somebody loaded it.
/// </summary>
/// <param name="Publication">What its database says about it, unfiltered.</param>
/// <param name="License">The web address of its license, or null when its database does not say.</param>
/// <param name="HasNoWebVersion">Whether its database has it only as a document.</param>
/// <param name="LatestAsOf">When its database last named this version as the latest one, or null when it never did.</param>
/// <param name="WebVersionPath">The file with the text of its web version, or null when it is not there.</param>
/// <param name="DocumentPath">The document, such as the PDF file, or null when it is not there.</param>
internal sealed record CachedPaper(Publication Publication, string? License, bool HasNoWebVersion, DateTimeOffset? LatestAsOf, string? WebVersionPath, string? DocumentPath)
{
    /// <summary>
    /// Finds the file for whoever wants to read the paper.
    /// </summary>
    /// <param name="wantsDocument">Whether the document is wanted, see PaperReference.WantsDocument.</param>
    /// <returns>The file, or null when the wanted form has to be loaded first.</returns>
    public string? FindFile(bool wantsDocument) => wantsDocument || this.HasNoWebVersion ? this.DocumentPath : this.WebVersionPath;
}