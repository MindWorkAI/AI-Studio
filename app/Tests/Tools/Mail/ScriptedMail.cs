using MimeKit;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// One mail of a ScriptedMailFolder: a plain text without attachments, or any mail a test puts together.
/// </summary>
/// <param name="Name">A name for the mail, which makes up its Message-ID and its subject.</param>
/// <param name="Uid">The UID the server gave the mail in its folder.</param>
/// <param name="Flags">Its flags, separated by spaces, e.g., "\Seen".</param>
/// <param name="Message">The mail, or null for a plain text named after it.</param>
internal sealed record ScriptedMail(string Name, long Uid, string Flags, MimeMessage? Message = null)
{
    private readonly ScriptedMimeParts? parts = Message is null ? null : new(Message);

    /// <summary>
    /// When the mail arrived, or null for one which counts as recent whatever the period of the mailbox.
    /// </summary>
    public DateTimeOffset? ReceivedAt { get; init; }

    /// <summary>
    /// The text of the mail, ending with a line break, as every mail does.
    /// </summary>
    public string Body => this.parts?.GetSection("TEXT") ?? $"The text of {this.Name}.\r\n";

    /// <summary>
    /// The structure of the mail, as the answer to BODYSTRUCTURE words it.
    /// </summary>
    public string Structure => this.parts?.Structure ?? $"""("TEXT" "PLAIN" ("CHARSET" "us-ascii") NIL NIL "7BIT" {this.Body.Length} 1 NIL NIL NIL NIL)""";

    /// <summary>
    /// The header block of the mail, the empty line at its end included.
    /// </summary>
    public string Headers => this.parts?.GetSection("HEADER") ?? string.Join("\r\n", [
        "From: Erika Musterfrau <erika.musterfrau@example.org>",
        "To: Max Mustermann <max.mustermann@example.org>",
        $"Subject: {this.Name}",
        "Date: Tue, 29 Dec 2026 09:00:00 +0100",
        $"Message-ID: <{this.Name}@example.org>",
        "Content-Type: text/plain; charset=us-ascii",
        string.Empty,
        string.Empty,
    ]);

    /// <summary>
    /// Reads a section of the mail, as the client names it in BODY.PEEK.
    /// </summary>
    /// <param name="section">The section, e.g., "HEADER", "1.2", or an empty one for the whole mail.</param>
    public string GetSection(string section) => section switch
    {
        "" => this.Headers + this.Body,
        "HEADER" => this.Headers,
        "TEXT" => this.Body,

        _ => this.parts?.GetSection(section) ?? throw new AssertionException($"The mail '{this.Name}' has no section '{section}'."),
    };
}