using AIStudio.Chat;

namespace AIStudio.Tools;

/// <summary>
/// Where content to export comes from, as far as the AI task which fills a document template needs to know.
/// </summary>
/// <remarks>
/// The AI task sends the content to a model. The restrictions of where the content was written decide which models
/// may see it. Without a model of its own, the AI task takes the one which the chat or assistant of the content uses
/// at the moment of the export, as long as that one may see the content, see DocumentTemplateFillingService.GetProviderOptions:
/// a user who selects another model in the chat before exporting chooses the model which fills the template. An export
/// without a source sends the content nowhere: it writes the content in place of the sample text of the template.
/// </remarks>
/// <param name="Name">The name of the chat or of the assistant, for the report of the prompt injection filter.</param>
/// <param name="Restrictions">What the content demands of every provider which sees it.</param>
/// <param name="ProviderId">The ID of the provider which the chat or assistant of the content uses at the moment of the export; null when there is none, or when the user must not learn it, e.g., while comparing models blindly.</param>
/// <param name="IsWrittenByModel">Whether a model wrote the content, rather than the user; only what a model wrote passes the prompt injection filter.</param>
public sealed record DocumentExportSource(string Name, ChatRestrictions Restrictions, string? ProviderId, bool IsWrittenByModel = true)
{
    /// <summary>
    /// The source of a message of a chat.
    /// </summary>
    /// <remarks>
    /// The provider is the one selected in the chat right now, not the one the chat stores: the chat stores a provider
    /// only when it sends a message, so a user who selects another model just to export would still get the former one.
    /// </remarks>
    /// <param name="chat">The chat; null while none is open.</param>
    /// <param name="selectedProvider">The provider selected in the chat.</param>
    /// <returns>The source.</returns>
    public static DocumentExportSource OfChat(ChatThread? chat, Settings.Provider selectedProvider) => new(
        chat?.Name ?? string.Empty,
        chat?.CaptureRestrictions() ?? ChatRestrictions.NONE,
        selectedProvider == Settings.Provider.NONE ? null : selectedProvider.Id);

    /// <summary>
    /// The same source for content which demands more, e.g., the answer to one file of a batch run, whose tools read
    /// something which only some providers may see.
    /// </summary>
    /// <param name="restrictions">What the content demands besides what this source demands.</param>
    /// <returns>The source with the stricter one of each restriction.</returns>
    public DocumentExportSource RestrictedBy(ChatRestrictions restrictions) => this with { Restrictions = this.Restrictions.StricterOf(restrictions) };
}