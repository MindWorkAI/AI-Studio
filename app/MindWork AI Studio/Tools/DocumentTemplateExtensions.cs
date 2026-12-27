using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools;

/// <summary>
/// What the export menu and the selections of document templates share: which templates they list,
/// and how they show each one.
/// </summary>
public static class DocumentTemplateExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DocumentTemplateExtensions).Namespace, nameof(DocumentTemplateExtensions));

    /// <param name="documentTemplates">The document templates, e.g., those of the settings.</param>
    extension(IEnumerable<DocumentTemplate> documentTemplates)
    {
        /// <summary>
        /// Returns the document templates of the given kind, in the order the settings list them.
        /// </summary>
        /// <param name="kind">The kind of template, one of the children of FileTypes.DOCUMENT_TEMPLATE.</param>
        /// <returns>The document templates whose file is of that kind.</returns>
        public IEnumerable<DocumentTemplate> Serving(FileTypeFilter kind) => documentTemplates.Where(documentTemplate => documentTemplate.Serves(kind));

        /// <summary>
        /// Finds the document template of the given kind with the given ID, e.g., the one a setting chose.
        /// </summary>
        /// <param name="kind">The kind of template, one of the children of FileTypes.DOCUMENT_TEMPLATE.</param>
        /// <param name="id">The ID of the document template; empty for no template.</param>
        /// <returns>The document template; null for an empty ID and for one which names no template of that kind.</returns>
        public DocumentTemplate? FindServing(FileTypeFilter kind, string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            return documentTemplates.Serving(kind).FirstOrDefault(documentTemplate => string.Equals(documentTemplate.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <param name="documentTemplate">The document template.</param>
    extension(DocumentTemplate documentTemplate)
    {
        /// <summary>
        /// The icon of the document template: the one of the organization for a template it manages.
        /// </summary>
        /// <remarks>
        /// An extension rather than a property of the record, which would end up in the stored settings.
        /// </remarks>
        public string Icon => documentTemplate.IsEnterpriseConfiguration ? AppIcons.ORGANIZATION : AppIcons.DOCUMENT_TEMPLATE;

        /// <summary>
        /// The kind of the template and the extension of its file, as the list of the templates shows
        /// it, e.g., "PowerPoint template (.potx)".
        /// </summary>
        /// <remarks>
        /// A new kind of template, which joins FileTypes.DOCUMENT_TEMPLATE, needs a name here as well.
        /// The names are translated here rather than taken from the file types, whose names are fixed
        /// in the language AI Studio started with.
        /// </remarks>
        public string TypeName
        {
            get
            {
                var kind = documentTemplate.Serves(FileTypes.MS_WORD_TEMPLATE) ? TB("Word template")
                    : documentTemplate.Serves(FileTypes.POWER_POINT_TEMPLATE) ? TB("PowerPoint template")
                    : TB("Unknown template");

                var extension = Path.GetExtension(documentTemplate.FilePath).ToLowerInvariant();
                return extension.Length > 0 ? $"{kind} ({extension})" : kind;
            }
        }
    }
}