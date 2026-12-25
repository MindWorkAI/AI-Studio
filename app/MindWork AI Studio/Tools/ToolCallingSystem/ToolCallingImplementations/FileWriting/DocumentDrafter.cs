using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.DocumentWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Turns what the model passed for a document into what DocumentWriter writes, with or without a document template.
/// </summary>
/// <param name="settingsManager">The settings, which say what becomes of placeholders without a value.</param>
/// <param name="disclosureService">Words the notice that AI generated the document.</param>
/// <param name="aiTask">Fills a template whose placeholders do not say where the text goes.</param>
/// <param name="logger">Where to report why a template or a text cannot be read.</param>
internal sealed class DocumentDrafter(SettingsManager settingsManager, AIGeneratedContentDisclosureService disclosureService, DocumentTemplateAITask aiTask, ILogger logger)
{
    /// <summary>
    /// Drafts a document without a template.
    /// </summary>
    /// <param name="content">The text of the document as Markdown.</param>
    public DocumentDraft Draft(string content) => new(content, disclosureService.DisclosureOf(content), Template: null, Issues: []);

    /// <summary>
    /// Drafts a document from a template.
    /// </summary>
    /// <remarks>
    /// When the placeholders of the template say where the text goes, the model filled it with its call, see
    /// PreparedTemplatePlanner. Otherwise, the AI task fills it while the document is written, see DocumentTemplateAITask;
    /// without the AI task, the text takes the place of the body, as in an export.
    /// </remarks>
    /// <param name="content">The text of the document as Markdown; blank when the placeholders hold everything.</param>
    /// <param name="input">What the call passed for the placeholders.</param>
    /// <param name="template">The template.</param>
    /// <param name="context">The call.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The template cannot be read, or does not take what the call passed.</exception>
    public async Task<DocumentDraft> DraftAsync(string content, DocumentTemplateInput input, NamedDocumentTemplate template, ToolExecutionContext context, CancellationToken token)
    {
        // The hash comes first: a change in between then shows when the document is written, see WordTemplateFilling.FileHash:
        var fileHash = await FillableDocumentTemplates.ReadAsync(template, documentTemplate => FileContentHash.ComputeAsync(documentTemplate.FilePath, token), logger);
        var reading = await FillableDocumentTemplates.ReadAsync(template, documentTemplate => WordDocumentFile.ReadOutlineAsync(documentTemplate.FilePath, logger, token), logger);
        var placeholders = PlaceholderStructure.Of(reading.Outline);
        var options = new WordPlaceholderFallbackOptions(settingsManager.ConfigurationData.DocumentTemplateFilling.UnfilledFields, I18N.I.Culture, DateOnly.FromDateTime(DateTime.Now));

        // The notice also belongs into a document which holds nothing but values:
        var disclosure = disclosureService.DisclosureOf(string.Join('\n', input.Values.Prepend(content)));
        var isPrepared = placeholders is { PlacesTheContent: true, Structure: not null };
        if (!isPrepared && input.NamesPlaceholders)
            throw DocumentTemplateRefusals.NotPrepared(template.Name);

        var draft = isPrepared
            ? this.DraftPrepared(content, input, template, reading, placeholders, options, disclosure, fileHash)
            : this.DraftUnprepared(content, template, options, disclosure, context);

        return draft with { Issues = [..draft.Issues, ..DescribeUnusable(placeholders.Issues)] };
    }

    private DocumentDraft DraftPrepared(string content, DocumentTemplateInput input, NamedDocumentTemplate template, WordTemplateReading reading, PlaceholderStructureResult placeholders, WordPlaceholderFallbackOptions options, string disclosure, string fileHash)
    {
        var planned = new PreparedTemplatePlanner(template.Name, reading.Outline, placeholders.Structure!, logger).PlanOf(content, input, disclosure, options.Today, options.Culture);
        var filling = new WordTemplateFilling(planned.Plan, reading.Map.Fingerprints, options.UnfilledFields, planned.Culture, fileHash);
        var preparation = new DocumentTemplateFillingPreparation(filling, DocumentTemplateFillingIssue.NONE, placeholders.HoldsPlaceholderOfTheContent);
        var writeTemplate = new DocumentWriteTemplate(template.Template.FilePath, planned.Content, MarkdownWordConverter.HeadingLevelsOf(planned.Markdown), options, _ => Task.FromResult(preparation));
        return new(planned.Markdown, disclosure, writeTemplate, planned.Issues, IsFilledByTheCall: true);
    }

    private DocumentDraft DraftUnprepared(string content, NamedDocumentTemplate template, WordPlaceholderFallbackOptions options, string disclosure, ToolExecutionContext context)
    {
        var wordContent = DocumentWriter.ContentOf(content, disclosure, logger) ?? throw DocumentTemplateRefusals.UnreadableMarkdown(template.Name, CreateDocumentTool.CONTENT_ARGUMENT);
        var preparation = aiTask.PreparationOf(template.Template.FilePath, wordContent, context);
        var writeTemplate = new DocumentWriteTemplate(template.Template.FilePath, wordContent, MarkdownWordConverter.HeadingLevelsOf(content), options, preparation);
        return new(content, disclosure, writeTemplate, preparation is null ? [$"The placeholders of the document template do not say where the text goes. {CreatedDocumentIssues.TEXT_REPLACED_THE_BODY}"] : []);
    }

    /// <summary>
    /// Says that placeholders stay in the document, e.g., one with a typing error in its name.
    /// </summary>
    /// <remarks>
    /// Only how many, since their names are texts of the template: Describe Document Template tells them, filtered.
    /// </remarks>
    private static IEnumerable<string> DescribeUnusable(IReadOnlyList<PlaceholderIssue> issues)
    {
        var count = issues.Distinct().Count();
        if (count > 0)
            yield return $"The document template holds placeholders which AI Studio cannot fill ({count}), so they stay in the document as they are.";
    }
}