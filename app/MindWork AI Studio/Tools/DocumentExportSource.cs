using AIStudio.Chat;
using AIStudio.Provider;

namespace AIStudio.Tools;

/// <summary>
/// Where content to export comes from, as far as the AI task which fills a document template needs to know.
/// </summary>
/// <remarks>
/// The AI task sends the content to a model. The restrictions of where the content was written decide which models
/// may see it, together with the minimum confidence of the chat or assistant which holds it, see Of. Without a model of
/// its own, the AI task takes the one which the chat or assistant of the content uses at the moment of the export, as
/// long as that one may see the content, see DocumentTemplateFillingService.GetProviderOptions: a user who selects
/// another model in the chat before exporting chooses the model which fills the template. An export without a source
/// sends the content nowhere: it writes the content in place of the sample text of the template.
/// </remarks>
/// <param name="Name">The name of the chat or of the assistant, for the report of the prompt injection filter.</param>
/// <param name="Restrictions">What the content demands of every provider which sees it.</param>
/// <param name="ProviderId">The ID of the provider which the chat or assistant of the content uses at the moment of the export; null when there is none, or when the user must not learn it, e.g., while comparing models blindly.</param>
/// <param name="IsWrittenByModel">Whether a model wrote the content, rather than the user; only what a model wrote passes the prompt injection filter.</param>
public sealed record DocumentExportSource(string Name, ChatRestrictions Restrictions, string? ProviderId, bool IsWrittenByModel = true)
{
    /// <summary>
    /// The source of content which a chat or an assistant holds.
    /// </summary>
    /// <remarks>
    /// A chat or an assistant lets only providers of its minimum confidence see what it holds. Its selection of providers
    /// keeps the others out, so its restrictions do not carry that minimum. The AI task which fills a template may take
    /// another provider, e.g., one picked for the task or the app-wide default, so the source demands the minimum itself.
    /// </remarks>
    /// <param name="name">The name of the chat or of the assistant.</param>
    /// <param name="restrictions">What the content demands, e.g., because of what the chat read.</param>
    /// <param name="providerId">The ID of the provider which the chat or assistant uses at the moment of the export; null for none.</param>
    /// <param name="minimumConfidence">The minimum confidence of the chat or assistant, e.g., from SettingsManager.GetMinimumConfidenceLevel.</param>
    /// <returns>The source, which demands the stricter one of both confidences.</returns>
    public static DocumentExportSource Of(string name, ChatRestrictions restrictions, string? providerId, ConfidenceLevel minimumConfidence) => new(
        name,
        restrictions.StricterOf(ChatRestrictions.NONE with { ProviderConfidence = minimumConfidence }),
        providerId);

    /// <summary>
    /// The source of a message of a chat.
    /// </summary>
    /// <remarks>
    /// The provider is the one selected in the chat right now, not the one the chat stores: the chat stores a provider
    /// only when it sends a message, so a user who selects another model just to export would still get the former one.
    /// </remarks>
    /// <param name="chat">The chat; null while none is open.</param>
    /// <param name="selectedProvider">The provider selected in the chat.</param>
    /// <param name="minimumConfidence">The minimum confidence of the chat, see Of.</param>
    /// <returns>The source.</returns>
    public static DocumentExportSource OfChat(ChatThread? chat, Settings.Provider selectedProvider, ConfidenceLevel minimumConfidence) => Of(
        chat?.Name ?? string.Empty,
        chat?.CaptureRestrictions() ?? ChatRestrictions.NONE,
        selectedProvider == Settings.Provider.NONE ? null : selectedProvider.Id,
        minimumConfidence);

    /// <summary>
    /// The same source for content which demands more, e.g., the answer to one file of a batch run, whose tools read
    /// something which only some providers may see.
    /// </summary>
    /// <param name="restrictions">What the content demands besides what this source demands.</param>
    /// <returns>The source with the stricter one of each restriction.</returns>
    public DocumentExportSource RestrictedBy(ChatRestrictions restrictions) => this with { Restrictions = this.Restrictions.StricterOf(restrictions) };
}