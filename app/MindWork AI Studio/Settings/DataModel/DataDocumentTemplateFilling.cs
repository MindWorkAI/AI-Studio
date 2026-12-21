using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// The settings of the AI task which fills a Word template with the content of an export.
/// </summary>
/// <remarks>
/// The task runs with every export into a Word template. Like the summary of a chat, it has no switch for its
/// preselection: without a provider of its own, the provider which wrote the content fills the template, and that
/// provider saw the content anyway.
/// </remarks>
public sealed class DataDocumentTemplateFilling(Expression<Func<Data, DataDocumentTemplateFilling>>? configSelection = null)
{
    /// <summary>
    /// The default constructor for the JSON deserializer.
    /// </summary>
    public DataDocumentTemplateFilling() : this(null)
    {
    }

    /// <summary>
    /// Whether an export fills the places of a Word template; otherwise, it only replaces the sample text of its body.
    /// </summary>
    public bool IsEnabled { get; set; } = ManagedConfiguration.Register(configSelection, n => n.IsEnabled, true);

    /// <summary>
    /// The provider which fills templates; empty for the one which wrote the content.
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, n => n.PreselectedProvider, string.Empty);

    /// <summary>
    /// The minimum confidence level of every provider which fills a template, the fallbacks included.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MinimumProviderConfidence, ConfidenceLevel.NONE);

    /// <summary>
    /// What an export does with a place which the AI did not fill.
    /// </summary>
    public UnfilledFieldsBehavior UnfilledFields { get; set; } = ManagedConfiguration.Register(configSelection, n => n.UnfilledFields, UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE);

    /// <summary>
    /// Whether the AI may write blocks of the content anew so that they fit the template, e.g., split a table into the
    /// places of the template; otherwise, it takes every block over word for word.
    /// </summary>
    public bool AdaptContent { get; set; } = ManagedConfiguration.Register(configSelection, n => n.AdaptContent, true);
}