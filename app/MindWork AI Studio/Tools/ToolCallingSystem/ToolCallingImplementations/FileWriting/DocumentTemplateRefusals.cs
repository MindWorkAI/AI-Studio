using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Says why a document template does not take what a call passed for it.
/// </summary>
/// <remarks>
/// As in FileWritingRefusals, each text states what is the case and leaves it to the model what to do about it. The
/// placeholders go by their names in the catalog, never by a text of the template, which would need the filter.
/// </remarks>
internal static class DocumentTemplateRefusals
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DocumentTemplateRefusals).Namespace, nameof(DocumentTemplateRefusals));

    /// <param name="template">The name of the template.</param>
    /// <param name="path">The path of the document, as the model knows it.</param>
    public static ToolExecutionBlockedException OtherFormat(string template, string path) => new($"A document from the document template '{template}' is a Word document (.docx), and '{path}' is none.", FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    /// <param name="template">The name of the template.</param>
    /// <param name="target">The file.</param>
    public static ToolExecutionBlockedException IsTheTemplate(string template, FileWriteTarget target) => new($"The file '{target.DisplayPath}' is the document template '{template}' itself, which the document would replace.", FileWritingErrorCodes.PATH_NOT_ALLOWED);

    /// <param name="template">The name of the template.</param>
    public static ToolExecutionBlockedException NotPrepared(string template) => Invalid($"The placeholders of the document template '{template}' do not say where the text of the document goes. AI Studio then fills it from '{CreateDocumentTool.CONTENT_ARGUMENT}' alone and takes neither '{CreateDocumentTool.PLACEHOLDERS_ARGUMENT}' nor '{CreateDocumentTool.ROWS_ARGUMENT}'.");

    /// <param name="template">The name of the template.</param>
    public static ToolExecutionBlockedException NothingToFill(string template) => Invalid($"The call holds nothing for the document template '{template}': '{CreateDocumentTool.CONTENT_ARGUMENT}' is empty, and there is no value for a placeholder either.");

    /// <param name="template">The name of the template.</param>
    /// <param name="structure">What its placeholders mean.</param>
    public static ToolExecutionBlockedException NoPlaceForTheContent(string template, DocumentStructure structure) => Invalid($"The document template '{template}' has no placeholder '{CreateDocumentTool.CONTENT_ARGUMENT}', so the text in '{CreateDocumentTool.CONTENT_ARGUMENT}' has no place in it. {DescribePlaceholders(structure)}");

    /// <param name="template">The name of the template.</param>
    /// <param name="name">The name of the placeholder, as the model wrote it.</param>
    /// <param name="structure">What the placeholders of the template mean.</param>
    public static ToolExecutionBlockedException UnknownPlaceholder(string template, string name, DocumentStructure structure) => Invalid($"The document template '{template}' has no placeholder '{name}' which a call can fill. {DescribePlaceholders(structure)}");

    /// <param name="name">The name of the placeholder.</param>
    public static ToolExecutionBlockedException GeneratedPlaceholder(string name) => Invalid($"AI Studio fills the placeholder '{name}' itself, so it takes no value.");

    public static ToolExecutionBlockedException ContentAsPlaceholder() => Invalid($"The placeholder '{CreateDocumentTool.CONTENT_ARGUMENT}' takes the text of the argument '{CreateDocumentTool.CONTENT_ARGUMENT}', not a value of '{CreateDocumentTool.PLACEHOLDERS_ARGUMENT}'.");

    /// <param name="name">The name of the placeholder.</param>
    public static ToolExecutionBlockedException PlaceholderOfRow(string name) => Invalid($"The placeholder '{name}' stands in a row which repeats for each entry, so its values belong into '{CreateDocumentTool.ROWS_ARGUMENT}', not into '{CreateDocumentTool.PLACEHOLDERS_ARGUMENT}'.");

    /// <param name="name">The name of the placeholder.</param>
    public static ToolExecutionBlockedException PlaceholderOutsideOfRows(string name) => Invalid($"The placeholder '{name}' stands in no row which repeats, so its value belongs into '{CreateDocumentTool.PLACEHOLDERS_ARGUMENT}', not into '{CreateDocumentTool.ROWS_ARGUMENT}'.");

    /// <param name="name">The name of the placeholder.</param>
    /// <param name="row">The number of the row, starting with 1; null for a placeholder outside of the rows.</param>
    public static ToolExecutionBlockedException FilledTwice(string name, int? row) => Invalid(row is null
        ? $"The call gives the placeholder '{name}' two values."
        : $"The call gives the placeholder '{name}' two values in row {row} of '{CreateDocumentTool.ROWS_ARGUMENT}'.");

    /// <param name="row">The number of the row, starting with 1.</param>
    /// <param name="first">The kind of entry its first placeholder belongs to.</param>
    /// <param name="second">The kind of entry another one belongs to.</param>
    public static ToolExecutionBlockedException MixedRow(int row, string first, string second) => Invalid($"Row {row} of '{CreateDocumentTool.ROWS_ARGUMENT}' mixes placeholders of '{first}' and of '{second}', but a row holds those of one kind of entry only.");

    /// <param name="row">The number of the row, starting with 1.</param>
    public static ToolExecutionBlockedException EmptyRow(int row) => Invalid($"Row {row} of '{CreateDocumentTool.ROWS_ARGUMENT}' holds no value at all.");

    /// <param name="template">The name of the template.</param>
    /// <param name="reason">Why the values do not fit, see DocumentTemplateFillingResult.Reason.</param>
    public static ToolExecutionBlockedException DoesNotFit(string template, string reason) => Invalid($"The values do not fit the document template '{template}': {reason}");

    /// <param name="template">The name of the template.</param>
    /// <param name="name">The placeholder which takes the text.</param>
    public static ToolExecutionBlockedException OpenMarkdown(string template, string name) => Invalid($"The Markdown for the placeholder '{name}' of the document template '{template}' never closes something, e.g., a code block or a formula, which would swallow the text of the next placeholder.");

    /// <param name="template">The name of the template.</param>
    /// <param name="name">The placeholder which takes the text.</param>
    public static ToolExecutionBlockedException UnreadableMarkdown(string template, string name) => Invalid($"The Markdown for the placeholder '{name}' of the document template '{template}' cannot be read, e.g., because it nests lists or quotes too deeply.");

    /// <param name="template">The name of the template.</param>
    public static ToolExecutionBlockedException NotFilled(string template) => Invalid(string.Format(TB("AI Studio could not fill the document template '{0}'. Its file may have changed meanwhile, or its placeholders stand where AI Studio cannot fill them. The log of AI Studio tells more."), template));

    private static ToolExecutionBlockedException Invalid(string message) => new(message, FileWritingErrorCodes.TEMPLATE_INVALID);

    /// <summary>
    /// Lists the placeholders which a call can fill.
    /// </summary>
    private static string DescribePlaceholders(DocumentStructure structure)
    {
        var placeholders = structure.Placeholders.Where(placeholder => !placeholder.IsGenerated).Select(placeholder => $"'{placeholder.Name}'").ToList();
        var fields = structure.Collections.SelectMany(collection => collection.Fields).Select(field => $"'{field.Name}'").ToList();
        var outside = placeholders.Count > 0 ? $"Its placeholders are: {string.Join(", ", placeholders)}." : "It has no placeholder outside of its rows.";
        return fields.Count > 0 ? $"{outside} The placeholders of its rows are: {string.Join(", ", fields)}." : $"{outside} It has no row which repeats.";
    }
}