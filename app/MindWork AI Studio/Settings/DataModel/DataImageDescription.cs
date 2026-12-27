using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// The settings of the AI task which describes images in words, e.g., for a tool which reads an image from a folder.
/// </summary>
/// <remarks>
/// Like the summary of a chat, the task has no switch for its preselection: without a provider of its own, it runs with
/// a fallback which the caller chooses, e.g., the provider of the chat which asks for the image. Whether the AI may read
/// images at all is a setting of the Files tools, see FilesToolSettingsFields.
/// </remarks>
public sealed class DataImageDescription(Expression<Func<Data, DataImageDescription>>? configSelection = null)
{
    /// <summary>
    /// The default constructor for the JSON deserializer.
    /// </summary>
    public DataImageDescription() : this(null)
    {
    }

    /// <summary>
    /// The provider which describes images; empty for a fallback.
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, n => n.PreselectedProvider, string.Empty);

    /// <summary>
    /// The minimum confidence level of every provider which describes an image, the fallbacks included.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MinimumProviderConfidence, ConfidenceLevel.NONE);
}