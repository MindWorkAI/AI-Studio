using System.Text.Json;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// The arguments with which the model names folders it changes, or moves mails into.
/// </summary>
internal static class MailFolderArguments
{
    /// <summary>
    /// What a model which named no existing folder should do.
    /// </summary>
    public const string WHERE_TO_FIND_FOLDERS = $"{ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID} finds the folders of a mailbox by their names, and shows the full path to pass.";

    /// <summary>
    /// What the name of a folder must not contain, for the schema and the refusal.
    /// </summary>
    private const string FORBIDDEN_CHARACTERS = @"without the characters '/', '\', '*', and '%'";

    /// <param name="builder">The schema of the tool.</param>
    extension(ToolParameterSchemaBuilder builder)
    {
        /// <summary>
        /// Adds the argument which names a folder, without its path.
        /// </summary>
        /// <param name="propertyName">The argument.</param>
        /// <param name="description">What the name is for, e.g., "The name of the new folder".</param>
        /// <returns>The schema, for further arguments.</returns>
        public ToolParameterSchemaBuilder AddFolderName(string propertyName, string description) => builder
            .RequiredString(propertyName, $"{description}: the name alone, without a path. At most {ImapMailboxConnector.MAX_FOLDER_NAME_LENGTH} characters, {FORBIDDEN_CHARACTERS}.");

        /// <summary>
        /// Adds the argument which names the mailbox, see ReadMailbox.
        /// </summary>
        /// <param name="mailboxIds">The IDs the model may pass, or none while no mailboxes are known.</param>
        /// <returns>The schema, for further arguments.</returns>
        public ToolParameterSchemaBuilder AddFolderMailbox(params string[] mailboxIds) => builder
            .OptionalStringArray(MailToolArguments.MAILBOX_IDS_ARGUMENT, "The ID of the one mailbox the folder belongs to, out of those listed in the description of this tool. Required when there are several mailboxes.", mailboxIds);
    }

    /// <summary>
    /// Reads the name of a folder.
    /// </summary>
    /// <remarks>
    /// Most servers separate the folders of a path by one of the slashes. Where a server uses another character, such as a
    /// dot, only the server knows, so MailboxFolderService checks the name once more.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="propertyName">The argument.</param>
    /// <param name="advice">What to do instead of passing a path, as a sentence for the model.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentException">The argument is missing or no name of a folder, with a message for the model to correct it by.</exception>
    public static string ReadFolderName(JsonElement arguments, string propertyName, string advice)
    {
        var name = ToolArgumentReader.ReadRequiredLine(arguments, propertyName, ImapMailboxConnector.MAX_FOLDER_NAME_LENGTH);
        return ImapMailboxConnector.IsValidFolderName(name, '/') && !name.Contains('\\')
            ? name
            : throw new ArgumentException($"Argument '{propertyName}' must be the name of a single folder, {FORBIDDEN_CHARACTERS}. {advice}");
    }

    /// <summary>
    /// Reads which mailbox the folder belongs to.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="offeredMailboxes">The mailboxes the model may change, in the order they are offered.</param>
    /// <returns>The mailbox.</returns>
    /// <exception cref="ArgumentException">The argument is wrong, or it is missing although there are several mailboxes.</exception>
    public static DataSourceMailbox ReadMailbox(JsonElement arguments, IReadOnlyList<DataSourceMailbox> offeredMailboxes)
    {
        var requestedIds = ToolArgumentReader.ReadOptionalChoices(arguments, MailToolArguments.MAILBOX_IDS_ARGUMENT, offeredMailboxes.Select(mailbox => mailbox.Id).ToList(), "only when there is a single mailbox");
        var mailboxes = requestedIds is null ? offeredMailboxes : offeredMailboxes.Where(mailbox => requestedIds.Contains(mailbox.Id, StringComparer.Ordinal)).ToList();
        return mailboxes.Count is 1
            ? mailboxes[0]
            : throw new ArgumentException($"Argument '{MailToolArguments.MAILBOX_IDS_ARGUMENT}' must name exactly one mailbox, but the call is about {mailboxes.Count}. Each call changes one folder of one mailbox.");
    }

    /// <summary>
    /// Finds a folder by the path the model wrote, regardless of case unless that leaves several.
    /// </summary>
    /// <remarks>
    /// A server may keep an umlaut as two characters, while a model writes it as a single one.
    /// </remarks>
    /// <param name="folderPaths">The full paths of the folders, each once.</param>
    /// <param name="writtenPath">The path the model wrote.</param>
    /// <returns>The full path of the folder, or null when there is none, or more than one.</returns>
    public static string? FindFolder(IReadOnlyList<string> folderPaths, string writtenPath)
    {
        if (folderPaths.Contains(writtenPath, StringComparer.Ordinal))
            return writtenPath;

        var similarPaths = folderPaths.Where(path => MailFolderChangeRules.IsSameName(path, writtenPath)).ToList();
        return similarPaths.Count is 1 ? similarPaths[0] : null;
    }
}