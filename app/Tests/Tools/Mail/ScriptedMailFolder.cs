using MimeKit;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// One folder of a ScriptedMailbox, which counts its UIDs and its changes as a real server does.
/// </summary>
/// <remarks>
/// A test may change it while the server answers about it on another thread.
/// </remarks>
/// <param name="name">The name of the folder, in ASCII and without spaces.</param>
/// <param name="attributes">What the server says about the folder, e.g., "\HasNoChildren \Drafts".</param>
internal sealed class ScriptedMailFolder(string name, string attributes)
{
    private readonly Lock stateLock = new();
    private readonly List<ScriptedMail> mails = [];

    private long highestModSeq = 1;

    public string Name => name;

    public string Attributes => attributes;

    public long UidValidity { get; set; } = 7;

    public long UidNext { get; private set; } = 1;

    public IReadOnlyList<ScriptedMail> Mails
    {
        get
        {
            lock (this.stateLock)
                return this.mails.ToList();
        }
    }

    /// <summary>
    /// How the folder stands, as the answer to STATUS words it.
    /// </summary>
    /// <param name="tracksChanges">Whether the server has CONDSTORE.</param>
    public string Status(bool tracksChanges)
    {
        lock (this.stateLock)
        {
            var unseenCount = this.mails.Count(mail => !mail.Flags.Contains(@"\Seen", StringComparison.Ordinal));
            var modSeq = tracksChanges ? $" HIGHESTMODSEQ {this.highestModSeq}" : string.Empty;
            return $"* STATUS {name} (UIDVALIDITY {this.UidValidity} UIDNEXT {this.UidNext} MESSAGES {this.mails.Count} UNSEEN {unseenCount}{modSeq})";
        }
    }

    /// <summary>
    /// The answer to EXAMINE.
    /// </summary>
    /// <param name="tracksChanges">Whether the server has CONDSTORE.</param>
    public IReadOnlyList<string> Examine(bool tracksChanges)
    {
        lock (this.stateLock)
            return
            [
                @"* FLAGS (\Answered \Flagged \Deleted \Seen \Draft)",
                $"* {this.mails.Count} EXISTS",
                "* 0 RECENT",
                $"* OK [UIDVALIDITY {this.UidValidity}] UIDs valid",
                $"* OK [UIDNEXT {this.UidNext}] Predicted next UID",
                tracksChanges ? $"* OK [HIGHESTMODSEQ {this.highestModSeq}] Highest" : "* OK [NOMODSEQ] Sorry",
                "OK [READ-ONLY] Done",
            ];
    }

    /// <summary>
    /// Puts a mail into the folder.
    /// </summary>
    /// <param name="mailName">The name of the mail. A mail of the same name in another folder is the same mail.</param>
    /// <param name="flags">Its flags, separated by spaces.</param>
    public void Add(string mailName, string flags = @"\Seen")
    {
        lock (this.stateLock)
        {
            this.mails.Add(new(mailName, this.UidNext++, flags));
            this.highestModSeq++;
        }
    }

    /// <summary>
    /// Puts a mail with several parts into the folder, e.g., one with HTML and images.
    /// </summary>
    /// <param name="mailName">The name of the mail, for the other methods of this class.</param>
    /// <param name="message">The mail.</param>
    /// <param name="flags">Its flags, separated by spaces.</param>
    public void Add(string mailName, MimeMessage message, string flags = @"\Seen")
    {
        lock (this.stateLock)
        {
            this.mails.Add(new(mailName, this.UidNext++, flags, message));
            this.highestModSeq++;
        }
    }

    /// <summary>
    /// Takes a mail out of the folder.
    /// </summary>
    /// <param name="mailName">The name of the mail.</param>
    public void Remove(string mailName)
    {
        lock (this.stateLock)
        {
            this.mails.RemoveAll(mail => mail.Name == mailName);
            this.highestModSeq++;
        }
    }

    /// <summary>
    /// Changes the flags of a mail.
    /// </summary>
    /// <param name="mailName">The name of the mail.</param>
    /// <param name="flags">Its flags from now on, separated by spaces.</param>
    public void SetFlags(string mailName, string flags)
    {
        lock (this.stateLock)
        {
            var index = this.mails.FindIndex(mail => mail.Name == mailName);
            this.mails[index] = this.mails[index] with { Flags = flags };
            this.highestModSeq++;
        }
    }
}