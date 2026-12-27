using AIStudio.Settings;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The document templates of the settings which the tools can fill, as the model names them.
/// </summary>
/// <remarks>
/// The model knows a template by the name which the user or the organization gave it, never by the path of its file,
/// which tells where somebody keeps their files. Only the export into a Word template can take the text of a model so
/// far, so the other templates stay out.
/// </remarks>
internal static class FillableDocumentTemplates
{
    /// <summary>
    /// The argument with the name of the template, which every tool names alike.
    /// </summary>
    public const string TEMPLATE_ARGUMENT = "template";

    /// <summary>
    /// Lists the templates.
    /// </summary>
    /// <remarks>
    /// An organization may give its template the name of one which the user has already. The second one then gets a
    /// number, as a file of the same name does, so that each name stands for one template.
    /// </remarks>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The templates, in the order of the settings.</returns>
    public static IReadOnlyList<NamedDocumentTemplate> Of(SettingsManager settingsManager)
    {
        var templates = new List<NamedDocumentTemplate>();
        foreach (var template in settingsManager.ConfigurationData.DocumentTemplates.Serving(FileTypes.MS_WORD_TEMPLATE))
        {
            // The names stand in a list with one line each:
            var givenName = string.Join(' ', template.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (givenName.Length == 0)
                continue;

            var name = givenName;
            for (var number = 2; Find(templates, name) is not null; number++)
                name = $"{givenName} ({number})";

            templates.Add(new(name, template));
        }

        return templates;
    }

    /// <summary>
    /// Finds the template which the model named.
    /// </summary>
    /// <param name="templates">The templates, see Of.</param>
    /// <param name="name">The name, as the model wrote it.</param>
    /// <exception cref="ToolExecutionBlockedException">No template has the name.</exception>
    public static NamedDocumentTemplate Get(IReadOnlyList<NamedDocumentTemplate> templates, string name) => Find(templates, name) ?? throw FileWritingRefusals.UnknownTemplate(name, templates);

    /// <summary>
    /// Reads the file of a template, and says so in the words of the tools when that fails.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="read">Reads what the tool needs to know about the template.</param>
    /// <param name="logger">Where to report why it cannot be read, with the path of its file.</param>
    /// <exception cref="ToolExecutionBlockedException">The file cannot be read, e.g., because it is gone.</exception>
    public static async Task<T> ReadAsync<T>(NamedDocumentTemplate template, Func<DocumentTemplate, Task<T>> read, ILogger logger)
    {
        try
        {
            return await read(template.Template);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The document template '{TemplatePath}' cannot be read for the AI.", template.Template.FilePath);
            throw FileWritingRefusals.UnreadableTemplate(template.Name);
        }
    }

    /// <remarks>
    /// Models write the same letter composed or decomposed, e.g., "ä", and may change the letter case.
    /// </remarks>
    private static NamedDocumentTemplate? Find(IEnumerable<NamedDocumentTemplate> templates, string name) => templates.FirstOrDefault(template => string.Equals(template.Name.Normalize(), name.Normalize(), StringComparison.OrdinalIgnoreCase));
}