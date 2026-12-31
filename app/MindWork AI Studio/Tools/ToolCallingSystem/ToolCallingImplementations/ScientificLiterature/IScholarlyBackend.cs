namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A database of scientific literature which the tools can ask, such as arXiv.
/// </summary>
/// <remarks>
/// What a database can do is said by the further interfaces it implements, such as IPublicationSearch. Registered in
/// Program.cs, it takes part in the tools and gets a group in their settings, where the user switches it on or off, see
/// ScholarlyDatabases.
/// </remarks>
internal interface IScholarlyBackend
{
    /// <summary>
    /// The name of the database, as its operator writes it. It is not translated.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The group of the settings which belong to this database, and the first part of the names of its fields.
    /// </summary>
    /// <remarks>
    /// An organization addresses the fields by it, so it must never change. The folder with the papers of the database bears
    /// the same name, see ScholarlyDocumentCache, so it consists of letters, digits, and hyphens.
    /// </remarks>
    public string SettingsGroup { get; }

    /// <summary>
    /// Tells the user what the database holds, what it learns with a search, and what its operator asks for.
    /// </summary>
    /// <returns>The text, in the language of the app.</returns>
    public string GetDescription();

    /// <summary>
    /// The pages of the operator which help to decide about the database, such as its terms of use.
    /// </summary>
    public IReadOnlyList<ToolSettingsGroupLink> GetLinks();
}