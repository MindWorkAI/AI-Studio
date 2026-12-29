namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// One mail of a ScriptedMailFolder: a plain text without attachments.
/// </summary>
/// <param name="Name">A name for the mail, which makes up its Message-ID and its subject.</param>
/// <param name="Uid">The UID the server gave the mail in its folder.</param>
/// <param name="Flags">Its flags, separated by spaces, e.g., "\Seen".</param>
internal sealed record ScriptedMail(string Name, long Uid, string Flags)
{
    /// <summary>
    /// The text of the mail, ending with a line break, as every mail does.
    /// </summary>
    public string Body => $"The text of {this.Name}.\r\n";

    /// <summary>
    /// The header block of the mail, the empty line at its end included.
    /// </summary>
    public string Headers => string.Join("\r\n", [
        "From: Erika Musterfrau <erika.musterfrau@example.org>",
        "To: Max Mustermann <max.mustermann@example.org>",
        $"Subject: {this.Name}",
        "Date: Tue, 29 Dec 2026 09:00:00 +0100",
        $"Message-ID: <{this.Name}@example.org>",
        "Content-Type: text/plain; charset=us-ascii",
        string.Empty,
        string.Empty,
    ]);
}