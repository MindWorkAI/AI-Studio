namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A paper which a model asks for, as far as its ID or its address tells.
/// </summary>
/// <param name="Provider">The database of the paper.</param>
/// <param name="Id">The ID, in the form of Publication.Id.</param>
/// <param name="IdOfAllVersions">The ID without a version, which all versions of the paper share.</param>
/// <param name="Version">The number of the version which the ID names, whose text never changes. Without one, the latest version is meant, which only the database knows.</param>
/// <param name="Address">The web address which the user sees, built from the ID.</param>
/// <param name="SharedAddresses">All addresses under which people pass the paper on, such as those of its abstract and of its PDF file.</param>
/// <param name="WantsDocument">Whether the document itself is meant, such as the PDF file, since its address was named. Otherwise, the text is wanted in the form which a model reads best.</param>
internal sealed record PaperReference(IPaperProvider Provider, string Id, string IdOfAllVersions, int? Version, string Address, IReadOnlyList<Uri> SharedAddresses, bool WantsDocument);