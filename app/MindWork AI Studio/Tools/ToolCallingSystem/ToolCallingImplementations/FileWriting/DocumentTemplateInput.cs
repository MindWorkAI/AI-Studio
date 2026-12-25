namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The document template which the model asked to fill, and what it passed for the placeholders besides the text of the document.
/// </summary>
/// <param name="Name">The name of the template, as the model wrote it, see FillableDocumentTemplates.Get.</param>
/// <param name="Placeholders">The placeholders outside of the rows with their values.</param>
/// <param name="Rows">The rows of tables which repeat for each entry, each with the placeholders of the row and their values.</param>
internal sealed record DocumentTemplateInput(string Name, IReadOnlyList<NamedArgumentValue> Placeholders, IReadOnlyList<IReadOnlyList<NamedArgumentValue>> Rows)
{
    /// <summary>
    /// Whether the model named any placeholder.
    /// </summary>
    public bool NamesPlaceholders => this.Placeholders.Count > 0 || this.Rows.Count > 0;

    /// <summary>
    /// Every value the model passed, in its order.
    /// </summary>
    public IEnumerable<string> Values => this.Placeholders.Concat(this.Rows.SelectMany(row => row)).Select(pair => pair.Value);
}