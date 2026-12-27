using System.Diagnostics;

using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Says why a document template does not take what a call passed for it.
/// </summary>
/// <remarks>
/// As in FileWritingRefusals, each text states what is the case, leaves it to the model what to do about it, and is in the
/// language of the app, since the user reads it as well. The placeholders go by their names in the catalog, never by a text
/// of the template, which would need the filter.
/// </remarks>
internal static class DocumentTemplateRefusals
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DocumentTemplateRefusals).Namespace, nameof(DocumentTemplateRefusals));

    /// <param name="template">The name of the template.</param>
    /// <param name="path">The path of the document, as the model knows it.</param>
    public static ToolExecutionBlockedException OtherFormat(string template, string path) => new(string.Format(TB("A document from the document template '{0}' is a Word document (.docx), and '{1}' is none."), template, path), FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    /// <param name="template">The name of the template.</param>
    /// <param name="target">The file.</param>
    public static ToolExecutionBlockedException IsTheTemplate(string template, FileWriteTarget target) => new(string.Format(TB("The file '{0}' is the document template '{1}' itself, which the document would replace."), target.DisplayPath, template), FileWritingErrorCodes.PATH_NOT_ALLOWED);

    /// <param name="template">The name of the template.</param>
    public static ToolExecutionBlockedException NotPrepared(string template) => Invalid(string.Format(TB("The placeholders of the document template '{0}' do not say where the text of the document goes. AI Studio then fills it from '{1}' alone and takes neither '{2}' nor '{3}'."), template, CreateDocumentTool.CONTENT_ARGUMENT, CreateDocumentTool.PLACEHOLDERS_ARGUMENT, CreateDocumentTool.ROWS_ARGUMENT));

    /// <param name="template">The name of the template.</param>
    public static ToolExecutionBlockedException NothingToFill(string template) => Invalid(string.Format(TB("The call contains nothing for the document template '{0}': '{1}' is empty, and there is no value for a placeholder either."), template, CreateDocumentTool.CONTENT_ARGUMENT));

    /// <param name="template">The name of the template.</param>
    /// <param name="structure">What its placeholders mean.</param>
    public static ToolExecutionBlockedException NoPlaceForTheContent(string template, DocumentStructure structure) => Invalid($"{string.Format(TB("The document template '{0}' has no placeholder '{1}', so the text in '{1}' has no place in it."), template, CreateDocumentTool.CONTENT_ARGUMENT)} {DescribePlaceholders(structure)}");

    /// <param name="template">The name of the template.</param>
    /// <param name="name">The name of the placeholder, as the model wrote it.</param>
    /// <param name="structure">What the placeholders of the template mean.</param>
    public static ToolExecutionBlockedException UnknownPlaceholder(string template, string name, DocumentStructure structure) => Invalid($"{string.Format(TB("The document template '{0}' has no placeholder '{1}' which the AI can fill."), template, name)} {DescribePlaceholders(structure)}");

    /// <param name="name">The name of the placeholder.</param>
    public static ToolExecutionBlockedException GeneratedPlaceholder(string name) => Invalid(string.Format(TB("AI Studio fills the placeholder '{0}' itself, so it takes no value."), name));

    public static ToolExecutionBlockedException ContentAsPlaceholder() => Invalid(string.Format(TB("The placeholder '{0}' takes the text of the argument '{0}', not a value of '{1}'."), CreateDocumentTool.CONTENT_ARGUMENT, CreateDocumentTool.PLACEHOLDERS_ARGUMENT));

    /// <param name="name">The name of the placeholder.</param>
    public static ToolExecutionBlockedException PlaceholderOfRow(string name) => Invalid(string.Format(TB("The placeholder '{0}' stands in a row which repeats for each entry, so its values belong into '{1}', not into '{2}'."), name, CreateDocumentTool.ROWS_ARGUMENT, CreateDocumentTool.PLACEHOLDERS_ARGUMENT));

    /// <param name="name">The name of the placeholder.</param>
    public static ToolExecutionBlockedException PlaceholderOutsideOfRows(string name) => Invalid(string.Format(TB("The placeholder '{0}' stands in no row which repeats, so its value belongs into '{1}', not into '{2}'."), name, CreateDocumentTool.PLACEHOLDERS_ARGUMENT, CreateDocumentTool.ROWS_ARGUMENT));

    /// <param name="name">The name of the placeholder.</param>
    /// <param name="row">The number of the row, starting with 1; null for a placeholder outside of the rows.</param>
    public static ToolExecutionBlockedException FilledTwice(string name, int? row) => Invalid(row is null
        ? string.Format(TB("The call gives the placeholder '{0}' two values."), name)
        : string.Format(TB("The call gives the placeholder '{0}' two values in row {1} of '{2}'."), name, row, CreateDocumentTool.ROWS_ARGUMENT));

    /// <param name="row">The number of the row, starting with 1.</param>
    /// <param name="first">The kind of entry its first placeholder belongs to.</param>
    /// <param name="second">The kind of entry another one belongs to.</param>
    public static ToolExecutionBlockedException MixedRow(int row, string first, string second) => Invalid(string.Format(TB("Row {0} of '{1}' mixes placeholders of '{2}' and of '{3}', but a row contains those of one kind of entry only."), row, CreateDocumentTool.ROWS_ARGUMENT, first, second));

    /// <param name="row">The number of the row, starting with 1.</param>
    public static ToolExecutionBlockedException EmptyRow(int row) => Invalid(string.Format(TB("Row {0} of '{1}' contains no value at all."), row, CreateDocumentTool.ROWS_ARGUMENT));

    /// <remarks>
    /// A value which does not fit gets a text of its own. Any other reason stays in English, since it was written for the
    /// model of the AI task which fills templates, and the checks of the planner leave hardly a case for one here.
    /// </remarks>
    /// <param name="template">The name of the template.</param>
    /// <param name="result">What the check of the values said.</param>
    public static ToolExecutionBlockedException DoesNotFit(string template, DocumentTemplateFillingResult result) => Invalid(result.ValueIssue is { } issue
        ? DescribeValueIssue(template, issue)
        : string.Format(TB("The values do not fit the document template '{0}': {1}"), template, result.Reason));

    /// <param name="template">The name of the template.</param>
    /// <param name="name">The placeholder which takes the text.</param>
    public static ToolExecutionBlockedException OpenMarkdown(string template, string name) => Invalid(string.Format(TB("The Markdown for the placeholder '{0}' of the document template '{1}' never closes something, e.g., a code block or a formula, which would swallow the text of the next placeholder."), name, template));

    /// <param name="template">The name of the template.</param>
    /// <param name="name">The placeholder which takes the text.</param>
    public static ToolExecutionBlockedException UnreadableMarkdown(string template, string name) => Invalid(string.Format(TB("The Markdown for the placeholder '{0}' of the document template '{1}' cannot be read, e.g., because it nests lists or quotes too deeply."), name, template));

    /// <param name="template">The name of the template.</param>
    public static ToolExecutionBlockedException NotFilled(string template) => Invalid(string.Format(TB("AI Studio could not fill the document template '{0}'. Its file may have changed meanwhile, or its placeholders stand where AI Studio cannot fill them. The log of AI Studio tells more."), template));

    private static ToolExecutionBlockedException Invalid(string message) => new(message, FileWritingErrorCodes.TEMPLATE_INVALID);

    private static string DescribeValueIssue(string template, SlotValueIssue issue) => issue.Kind switch
    {
        SlotValueIssueKind.NEITHER_TRUE_NOR_FALSE => string.Format(TB("The value for the check box '{0}' of the document template '{1}' is neither true nor false."), issue.Slot, template),
        SlotValueIssueKind.NO_DATE => string.Format(TB("The value for the placeholder '{0}' of the document template '{1}' is no date of the form YYYY-MM-DD."), issue.Slot, template),
        SlotValueIssueKind.NO_TIME => string.Format(TB("The value for the placeholder '{0}' of the document template '{1}' is no time of the form HH:mm."), issue.Slot, template),
        SlotValueIssueKind.NO_NUMBER => string.Format(TB("The value for the placeholder '{0}' of the document template '{1}' should be a number, but contains no digit."), issue.Slot, template),
        SlotValueIssueKind.NOT_IN_LIST => string.Format(TB("The value for the placeholder '{0}' of the document template '{1}' is none of those which its list offers."), issue.Slot, template),
        SlotValueIssueKind.TOO_LONG => string.Format(TB("The value for the placeholder '{0}' of the document template '{1}' has {2} characters, but there is room for {3} only."), issue.Slot, template, issue.Actual, issue.Limit),
        SlotValueIssueKind.TOO_MANY_LINES => string.Format(TB("The value for the placeholder '{0}' of the document template '{1}' has {2} lines, but there is room for {3} only."), issue.Slot, template, issue.Actual, issue.Limit),
        _ => throw new UnreachableException($"A value does not fit its place in a document template, but for no known reason ({issue.Kind}).")
    };

    /// <summary>
    /// Lists the placeholders which a call can fill.
    /// </summary>
    private static string DescribePlaceholders(DocumentStructure structure)
    {
        var placeholders = structure.Placeholders.Where(placeholder => !placeholder.IsGenerated).Select(placeholder => $"'{placeholder.Name}'").ToList();
        var fields = structure.Collections.SelectMany(collection => collection.Fields).Select(field => $"'{field.Name}'").ToList();
        var outside = placeholders.Count > 0 ? string.Format(TB("The placeholders of the document template are: {0}."), string.Join(", ", placeholders)) : TB("The document template has no placeholder outside of rows which repeat.");
        var inRows = fields.Count > 0 ? string.Format(TB("The placeholders of its rows which repeat are: {0}."), string.Join(", ", fields)) : TB("The document template has no row which repeats.");
        return $"{outside} {inRows}";
    }
}