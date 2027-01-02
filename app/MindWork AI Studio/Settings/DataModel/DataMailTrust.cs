using System.Linq.Expressions;

using AIStudio.Provider;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// The settings of the AI task which checks a mail for warning signs of a fraud.
/// </summary>
/// <remarks>
/// Like the description of images, the task has no switch for its preselection: without a provider of its own, it runs with a
/// fallback, see MailTrustService.GetProviderOptions. In addition to the minimum here, every provider has to reach the
/// confidence which the mailbox demands.
/// </remarks>
public sealed class DataMailTrust(Expression<Func<Data, DataMailTrust>>? configSelection = null)
{
    /// <summary>
    /// The default constructor for the JSON deserializer.
    /// </summary>
    public DataMailTrust() : this(null)
    {
    }

    /// <summary>
    /// The provider which checks mails; empty for a fallback.
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, n => n.PreselectedProvider, string.Empty);

    /// <summary>
    /// The minimum confidence level of every provider which checks a mail, the fallbacks included.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, n => n.MinimumProviderConfidence, ConfidenceLevel.NONE);
}