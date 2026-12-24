namespace AIStudio.Tools.Security;

/// <summary>
/// Where filtered content came from.
/// </summary>
/// <param name="Kind">What kind of source it is.</param>
/// <param name="Label">The whole name of the source, such as the path of a file.</param>
public readonly record struct PromptInjectionSource(PromptInjectionSourceKind Kind, string Label)
{
    /// <summary>
    /// The short name of the source, which tells the user what it was without giving away where they keep it.
    /// </summary>
    public string NotificationLabel { get; init; } = Kind is PromptInjectionSourceKind.FILE_CONTENT or PromptInjectionSourceKind.CHAT_ATTACHMENT
        ? Path.GetFileName(Label)
        : Label;

    public static PromptInjectionSource WebContent(string url) => new(PromptInjectionSourceKind.WEB_CONTENT, url);

    public static PromptInjectionSource FileContent(string filePath) => new(PromptInjectionSourceKind.FILE_CONTENT, filePath);

    public static PromptInjectionSource ChatAttachment(string filePath) => new(PromptInjectionSourceKind.CHAT_ATTACHMENT, filePath);

    /// <summary>
    /// A passage found in a data source.
    /// </summary>
    /// <param name="dataSourceName">The name of the data source.</param>
    /// <param name="path">Where the passage is, such as the path of a file, the address of a page, or whatever an ERI server names.</param>
    public static PromptInjectionSource RetrievalContext(string dataSourceName, string path) => new(PromptInjectionSourceKind.RETRIEVAL_CONTEXT, $"{dataSourceName}: {path}")
    {
        NotificationLabel = LastPartOf(path) is { Length: > 0 } name ? $"{dataSourceName}: {name}" : dataSourceName,
    };

    public static PromptInjectionSource DataSourceDescription(string dataSourceName) => new(PromptInjectionSourceKind.DATA_SOURCE_DESCRIPTION, dataSourceName);

    /// <summary>
    /// The content of the mails of one mailbox, its header fields included.
    /// </summary>
    /// <remarks>
    /// Named after the mailbox alone, never after a mail: the label ends up in the log, which keeps
    /// no subjects and no addresses. It also makes all mails of a mailbox one source, so a sync
    /// which filtered ten mails reports one mailbox instead of ten mails.
    /// </remarks>
    /// <param name="mailboxName">The name of the mailbox.</param>
    public static PromptInjectionSource MailContent(string mailboxName) => new(PromptInjectionSourceKind.MAIL_CONTENT, mailboxName);

    /// <summary>
    /// What an AI wrote, sent on to an assistant or into a new chat.
    /// </summary>
    /// <remarks>
    /// An answer may repeat what the AI read, such as a web page or a mail, and the instructions hidden
    /// there with it. Named after the chat or the assistant the answer comes from, as the user knows it.
    /// </remarks>
    /// <param name="senderName">The name of the chat or of the assistant.</param>
    public static PromptInjectionSource ModelAnswer(string senderName) => new(PromptInjectionSourceKind.MODEL_ANSWER, senderName);

    /// <summary>
    /// What a tool returned, filtered by the tool executor for a tool which cannot filter itself.
    /// </summary>
    /// <remarks>
    /// See ToolResultFiltering.BY_HOST. Named after the tool as the user knows it, so all calls of
    /// one tool within an action report as one source.
    /// </remarks>
    /// <param name="toolName">The display name of the tool.</param>
    public static PromptInjectionSource ToolResult(string toolName) => new(PromptInjectionSourceKind.TOOL_RESULT, toolName);

    /// <summary>
    /// What a tool which arrived from outside the app tells the model about itself, such as its description.
    /// </summary>
    /// <remarks>
    /// The definition of a tool a plugin defines reaches the model with every request, as part of the
    /// tools it is offered. Named after the tool as the user knows it.
    /// </remarks>
    /// <param name="toolName">The display name of the tool.</param>
    public static PromptInjectionSource ToolDefinition(string toolName) => new(PromptInjectionSourceKind.TOOL_DEFINITION, toolName);

    /// <summary>
    /// The paths of files and folders found below a folder, such as by the file search.
    /// </summary>
    /// <remarks>
    /// Anybody who can put a file into a folder of the user names it, e.g., through a download or an
    /// attachment. Named after the folder as the user knows it, never after a file, so a search which
    /// filtered ten names reports one folder.
    /// </remarks>
    /// <param name="folderName">The name of the folder, as the user knows it.</param>
    public static PromptInjectionSource FileNames(string folderName) => new(PromptInjectionSourceKind.FILE_NAMES, folderName);

    /// <summary>
    /// The name of one file which goes to the model along with its content, such as an attachment.
    /// </summary>
    /// <remarks>
    /// Named after the file, since the user chose it and has to know which one it was.
    /// </remarks>
    /// <param name="filePath">The path of the file, or its name when nobody knows the path anymore.</param>
    public static PromptInjectionSource FileName(string filePath) => new(PromptInjectionSourceKind.FILE_NAMES, filePath)
    {
        NotificationLabel = LastPartOf(filePath),
    };

    /// <summary>
    /// The last part of a path, whichever system wrote it: an ERI server may run on another one.
    /// </summary>
    private static string LastPartOf(string path)
    {
        var trimmedPath = path.TrimEnd('/', '\\');
        return trimmedPath[(trimmedPath.LastIndexOfAny(['/', '\\']) + 1)..];
    }
}