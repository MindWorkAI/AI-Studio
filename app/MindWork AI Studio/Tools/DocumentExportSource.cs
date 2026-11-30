using AIStudio.Chat;

namespace AIStudio.Tools;

/// <summary>
/// Where content to export comes from, as far as the AI task which fills a document template needs to know.
/// </summary>
/// <remarks>
/// The AI task sends the content to a model. The restrictions of where the content was written decide which models
/// may see it, and the model which wrote it saw it already, so it fills the template when the AI task has no model of
/// its own, see DocumentTemplateFillingService.GetProviderOptions. An export without a source sends the content
/// nowhere: it writes the content in place of the sample text of the template.
/// </remarks>
/// <param name="Name">The name of the chat or of the assistant, for the report of the prompt injection filter.</param>
/// <param name="Restrictions">What the content demands of every provider which sees it.</param>
/// <param name="AuthorProviderId">The ID of the provider which wrote the content; null when it is unknown, or when the user must not learn it, e.g., while comparing models blindly.</param>
/// <param name="IsWrittenByModel">Whether a model wrote the content, rather than the user; only what a model wrote passes the prompt injection filter.</param>
public sealed record DocumentExportSource(string Name, ChatRestrictions Restrictions, string? AuthorProviderId, bool IsWrittenByModel = true);