using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// Finds the mail which a model names by its ID, for the tools which work on a single mail.
/// </summary>
internal static class RequestedMail
{
    /// <summary>
    /// The argument with the ID of the mail.
    /// </summary>
    public const string MAIL_ID_ARGUMENT = "mail_id";

    /// <summary>
    /// Reads the ID of the mail.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The ID, in the form in which the index stores it.</returns>
    /// <exception cref="ArgumentException">The ID is missing or cannot be one, with a message for the model to correct it by.</exception>
    public static string ReadId(JsonElement arguments) => MailToolArguments.ParseMailId($"Argument '{MAIL_ID_ARGUMENT}'", ToolArgumentReader.ReadRequiredString(arguments, MAIL_ID_ARGUMENT));

    /// <summary>
    /// Finds the mail in the mailboxes the chat may read.
    /// </summary>
    /// <param name="retrievalService">Reads the mailboxes.</param>
    /// <param name="providerConfidence">The confidence of the provider the call came from.</param>
    /// <param name="mailId">The ID of the mail.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The mail.</returns>
    /// <exception cref="ArgumentException">None of these mailboxes holds the mail.</exception>
    public static async Task<MailReading> FindAsync(MailboxRetrievalService retrievalService, ConfidenceLevel providerConfidence, string mailId, CancellationToken token) =>
        await retrievalService.ReadAsync(providerConfidence, mailId, token) ?? throw NotFound();

    /// <summary>
    /// The refusal for a mail which no mailbox of the chat holds.
    /// </summary>
    public static ArgumentException NotFound() => new($"Argument '{MAIL_ID_ARGUMENT}' names no mail in the mailboxes you may read. Take the mail_id from a result of search_mails. A mail which was deleted, or moved out of the folders AI Studio indexes, cannot be read any more.");
}