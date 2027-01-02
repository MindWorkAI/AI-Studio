namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// A link of a mail which leads to the web.
/// </summary>
/// <param name="Server">The server it leads to, in Unicode and in lower case, without a port.</param>
/// <param name="NamedServer">The server which the text of the link names, or empty when the text names none.</param>
public sealed record MailLink(string Server, string NamedServer);