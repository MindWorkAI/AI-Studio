using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.PowerPoint;
using AIStudio.Tools.Rust;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

namespace AIStudio.Tools;

/// <summary>
/// Reads which placeholders of AI Studio a document template holds and which of them AI Studio cannot fill, so that its
/// author can check the template, e.g., for a typing error in a name.
/// </summary>
/// <remarks>
/// It reads a template the way an export or the Slide Assistant reads it, so that it reports what they would do:
/// PlaceholderStructure tells it for a Word template, PresentationTemplate for a PowerPoint template. No text of the
/// template goes anywhere but to the user who checks it.
/// </remarks>
public static class DocumentTemplatePlaceholderCheck
{
    /// <summary>
    /// Reads the placeholders of a document template.
    /// </summary>
    /// <remarks>
    /// Throws a DocumentTooLargeException when the XML of the template does not fit into the memory of this computer,
    /// and whatever reading its file throws, e.g., when the file is missing.
    /// </remarks>
    /// <param name="documentTemplate">The template.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The placeholders and the issues; none of either for a kind of template which takes no placeholders.</returns>
    public static async Task<DocumentTemplatePlaceholders> ReadAsync(DocumentTemplate documentTemplate, ILogger logger, CancellationToken token)
    {
        if (documentTemplate.Serves(FileTypes.MS_WORD_TEMPLATE))
        {
            var reading = await WordDocumentFile.ReadOutlineAsync(documentTemplate.FilePath, logger, token);
            return OfWord(PlaceholderStructure.Of(reading.Outline));
        }

        if (documentTemplate.Serves(FileTypes.POWER_POINT_TEMPLATE))
        {
            // The Open XML SDK works synchronously, so it runs off the thread of the UI:
            var template = await Task.Run(() => PresentationTemplate.ReadFile(documentTemplate.FilePath, logger), token);
            return OfPresentation(template);
        }

        return new DocumentTemplatePlaceholders([], [], null);
    }

    private static DocumentTemplatePlaceholders OfWord(PlaceholderStructureResult result)
    {
        var names = result.Structure is { } structure
            ? structure.Placeholders.Select(placeholder => placeholder.Name).Concat(structure.Collections.SelectMany(collection => collection.Fields.Select(field => field.Name)))
            : [];

        var placeholders = names
            .Select(name => PlaceholderCatalog.TryFind(name, out var placeholder) ? placeholder : null)
            .OfType<TemplatePlaceholder>()
            .DistinctBy(placeholder => placeholder.Name)
            .ToList();

        return new DocumentTemplatePlaceholders(placeholders, result.Issues, result.PlacesTheContent);
    }

    private static DocumentTemplatePlaceholders OfPresentation(PresentationTemplate template)
    {
        // Besides the markers in texts, a prompt text of a slide layout which is one placeholder tells what its slot is for:
        var placeholders = template.Placeholders
            .Select(found => found.Placeholder)
            .Concat(template.Families.SelectMany(family => family.Slots).Select(slot => slot.Meaning).OfType<TemplatePlaceholder>())
            .DistinctBy(placeholder => placeholder.Name)
            .ToList();

        return new DocumentTemplatePlaceholders(placeholders, template.PlaceholderIssues, null);
    }
}