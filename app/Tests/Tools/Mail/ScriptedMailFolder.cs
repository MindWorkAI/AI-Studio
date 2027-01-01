using MimeKit;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// One folder of a ScriptedMailbox, which counts its UIDs and its changes as a real server does.
/// </summary>
/// <remarks>
/// A test may change it while the server answers about it on another thread.
/// </remarks>
/// <param name="name">The name of the folder as the server writes it, i.e., beyond ASCII in the encoding of IMAP.</param>
/// <param name="attributes">What the server says about the folder, e.g., "\HasNoChildren \Drafts".</param>
internal sealed class ScriptedMailFolder(string name, string attributes)
{
    private readonly Lock stateLock = new();
    private readonly List<ScriptedMail> mails = [];

    private long highestModSeq = 1;

    public string Name { get; set; } = name;

    public string Attributes => attributes;

    public long UidValidity { get; set; } = 7;

    public long UidNext { get; private set; } = 1;

    /// <summary>
    /// Whether the server lets nobody change the folder, such as one which somebody else shares.
    /// </summary>
    public bool IsReadOnly { get; set; }

    /// <summary>
    /// The flags the server keeps beyond the connection, separated by spaces.
    /// </summary>
    public string PermanentFlags { get; set; } = @"\Answered \Flagged \Deleted \Seen \Draft \*";

    /// <summary>
    /// Whether the server refuses to remove mails from the folder.
    /// </summary>
    public bool RefusesExpunge { get; set; }

    /// <summary>
    /// Whether a mail stays in the folder although it was moved, as in the one for all mails at Gmail.
    /// </summary>
    public bool KeepsMovedMails { get; set; }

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
            return $"* STATUS \"{this.Name}\" (UIDVALIDITY {this.UidValidity} UIDNEXT {this.UidNext} MESSAGES {this.mails.Count} UNSEEN {unseenCount}{modSeq})";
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
    /// The answer to SELECT.
    /// </summary>
    /// <param name="tracksChanges">Whether the server has CONDSTORE.</param>
    public IReadOnlyList<string> Select(bool tracksChanges) =>
    [
        ..this.Examine(tracksChanges).SkipLast(1),
        $"* OK [PERMANENTFLAGS ({this.PermanentFlags})] Limited",
        this.IsReadOnly ? "OK [READ-ONLY] Done" : "OK [READ-WRITE] Done",
    ];

    /// <summary>
    /// Adds a flag to mails, or takes it away (STORE).
    /// </summary>
    /// <param name="uids">The UIDs of the mails. Those which are gone are left out, as a server does.</param>
    /// <param name="flags">The flags to add or to take away.</param>
    /// <param name="isAdded">Whether to add them.</param>
    public void Store(IReadOnlyCollection<long> uids, IReadOnlyCollection<string> flags, bool isAdded)
    {
        lock (this.stateLock)
        {
            for (var index = 0; index < this.mails.Count; index++)
            {
                if (!uids.Contains(this.mails[index].Uid))
                    continue;

                var otherFlags = this.mails[index].Flags.Split(' ', StringSplitOptions.RemoveEmptyEntries).Except(flags);
                this.mails[index] = this.mails[index] with { Flags = string.Join(' ', isAdded ? otherFlags.Concat(flags) : otherFlags) };
            }

            this.highestModSeq++;
        }
    }

    /// <summary>
    /// Copies mails into another folder, with their flags (COPY).
    /// </summary>
    /// <param name="uids">The UIDs of the mails. Those which are gone are left out, as a server does.</param>
    /// <param name="target">The other folder.</param>
    /// <returns>The new UID of each copied mail, by its old one.</returns>
    public IReadOnlyDictionary<long, long> CopyTo(IReadOnlyCollection<long> uids, ScriptedMailFolder target) => this.Mails.Where(mail => uids.Contains(mail.Uid)).ToDictionary(mail => mail.Uid, target.Receive);

    /// <summary>
    /// Removes mails for good (EXPUNGE).
    /// </summary>
    /// <param name="uids">The UIDs of the mails.</param>
    /// <returns>What the server announces about it.</returns>
    public IReadOnlyList<string> Expunge(IReadOnlyCollection<long> uids)
    {
        lock (this.stateLock)
        {
            var announcements = new List<string>();
            for (var index = this.mails.Count - 1; index >= 0; index--)
            {
                if (!uids.Contains(this.mails[index].Uid))
                    continue;

                this.mails.RemoveAt(index);
                announcements.Add($"* {index + 1} EXPUNGE");
            }

            this.highestModSeq++;
            return announcements;
        }
    }

    private long Receive(ScriptedMail mail)
    {
        lock (this.stateLock)
        {
            this.highestModSeq++;
            this.mails.Add(mail with { Uid = this.UidNext });
            return this.UidNext++;
        }
    }

    /// <summary>
    /// Puts a mail into the folder.
    /// </summary>
    /// <param name="mailName">The name of the mail. A mail of the same name in another folder is the same mail.</param>
    /// <param name="flags">Its flags, separated by spaces.</param>
    /// <param name="receivedAt">When it arrived, cf. ScriptedMail.ReceivedAt.</param>
    public void Add(string mailName, string flags = @"\Seen", DateTimeOffset? receivedAt = null)
    {
        lock (this.stateLock)
        {
            this.mails.Add(new(mailName, this.UidNext++, flags) { ReceivedAt = receivedAt });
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