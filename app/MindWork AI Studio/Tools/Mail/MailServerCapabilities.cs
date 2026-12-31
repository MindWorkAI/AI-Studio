using MailKit.Net.Imap;

namespace AIStudio.Tools.Mail;

/// <summary>
/// What an IMAP server says it can do, in a form which may go into the log.
/// </summary>
/// <remarks>
/// The names come from the server, so they are the text of somebody else, and nothing keeps a server
/// from putting a host name, an address, or a line break into one. A name is therefore kept only when
/// it consists of the characters such names are made of, and a name which does not is counted
/// instead, cf. OmittedNames. A dot, a colon, a slash, or an at sign belongs to an address and to no
/// capability AI Studio could make use of.<br/><br/>
/// Hardly anybody knows what such a name stands for. So the log explains those which matter for a
/// mailbox, cf. Explanation, and lists all names behind it.
/// </remarks>
/// <param name="AcceptsPassword">Whether the server lets somebody sign in with a username and a password. It says so before the sign-in; many servers leave it out afterward.</param>
/// <param name="SupportsIdle">Whether the server reports changes of the open folder on its own (IDLE).</param>
/// <param name="SupportsNotify">Whether the server reports changes of all folders on its own (NOTIFY).</param>
/// <param name="SupportsChangeTracking">Whether the server tells which mails changed since a point it handed out before (CONDSTORE).</param>
/// <param name="SupportsListStatus">Whether the server lists all folders together with how they stand (LIST-STATUS).</param>
/// <param name="SupportsSafeMoving">Whether the server can move single mails and tells where they went (UIDPLUS), cf. ImapMailboxConnector.MovesMailsSafely.</param>
/// <param name="SupportsMove">Whether the server moves mails in a single step (MOVE).</param>
/// <param name="Names">The names of everything the server offers, sorted, those AI Studio does not know included.</param>
/// <param name="OmittedNames">How many names are not among them, since they look like no capability or there are too many.</param>
internal sealed record MailServerCapabilities(bool AcceptsPassword, bool SupportsIdle, bool SupportsNotify, bool SupportsChangeTracking, bool SupportsListStatus, bool SupportsSafeMoving, bool SupportsMove, IReadOnlyList<string> Names, int OmittedNames)
{
    /// <summary>
    /// The longest name which is kept. The longest known ones have about 30 characters.
    /// </summary>
    internal const int MAX_NAME_LENGTH = 50;

    /// <summary>
    /// How many names are kept at most. Servers with many extensions offer about 60.
    /// </summary>
    internal const int MAX_NAMES = 150;

    private const string PLAIN_SIGN_IN = "AUTH=PLAIN";

    /// <summary>
    /// Reads what the server said last.
    /// </summary>
    /// <remarks>
    /// The IMAP client changes its capabilities in place, so this copies whatever is needed.
    /// </remarks>
    /// <param name="capabilities">The capabilities of the IMAP client.</param>
    /// <returns>What the server offers at this moment.</returns>
    public static MailServerCapabilities Read(ImapCapabilities capabilities)
    {
        var names = capabilities.Names
            .Where(IsCapabilityName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MAX_NAMES)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new(
            capabilities.Names.Contains(PLAIN_SIGN_IN, StringComparer.OrdinalIgnoreCase) || !capabilities.Contains(ImapCapability.LoginDisabled),
            capabilities.Contains(ImapCapability.Idle),
            capabilities.Contains(ImapCapability.Notify),
            capabilities.Contains(ImapCapability.CondStore),
            capabilities.Contains(ImapCapability.ListStatus),
            capabilities.Contains(ImapCapability.UidPlus),
            capabilities.Contains(ImapCapability.Move),
            names,
            capabilities.Names.Distinct(StringComparer.OrdinalIgnoreCase).Count() - names.Count);
    }

    /// <summary>
    /// What the server can do for a mailbox, and what follows when it cannot, in words for somebody who does not know IMAP.
    /// </summary>
    /// <remarks>
    /// It goes on after the name of the server, e.g., "can …. It cannot …", without a period at the
    /// end. Ask for it only after the sign-in, since many servers do not say all of this before. Keep
    /// it true: whoever makes AI Studio use an ability, or changes how long something takes, such as
    /// MailboxBaseline.FULL_PASS_INTERVAL or the times of MailboxWatchTimings, changes the words here
    /// as well.
    /// </remarks>
    public string Explanation
    {
        get
        {
            List<string> abilities = [];
            List<string> limits = [];

            if (this.SupportsListStatus)
                abilities.Add("tell in a single answer which folders changed (LIST-STATUS)");
            else
                limits.Add("tell in a single answer which folders changed (LIST-STATUS), so AI Studio asks about each folder in turn, and changes outside the inbox may take about a quarter of an hour to arrive");

            if (this.SupportsChangeTracking)
                abilities.Add("tell which mails got or lost a star since the last sync (CONDSTORE)");
            else
                limits.Add("tell which mails got or lost a star since the last sync (CONDSTORE), so such a change may take about an hour to arrive in AI Studio");

            if (this.SupportsIdle)
                abilities.Add("announce changes in one folder right away (IDLE), so new and deleted mails in the inbox usually arrive in AI Studio within seconds");
            else
                limits.Add("announce changes in one folder right away (IDLE), so AI Studio asks about the inbox every minute");

            if (this.SupportsNotify)
                abilities.Add("announce changes in all folders right away (NOTIFY), which AI Studio does not use yet");
            else
                limits.Add("announce changes in all folders right away (NOTIFY)");

            if (this.SupportsSafeMoving)
                abilities.Add("move single mails without touching any other one (UIDPLUS)");
            else
                limits.Add("move single mails without touching any other one (UIDPLUS), so AI Studio moves no mails on this server");

            if (this.SupportsMove)
                abilities.Add("move mails in a single step (MOVE)");
            else if (this.SupportsSafeMoving)
                limits.Add("move mails in a single step (MOVE), so AI Studio copies them into the other folder first and then removes just these from the old one");
            else
                limits.Add("move mails in a single step (MOVE)");

            List<string> sentences = [];
            if (abilities.Count > 0)
                sentences.Add($"can: {string.Join("; ", abilities)}");

            if (limits.Count > 0)
                sentences.Add($"cannot: {string.Join("; ", limits)}");

            return string.Join(". It ", sentences);
        }
    }

    /// <summary>
    /// The names in one line, and how many are missing from it.
    /// </summary>
    public string NamesText
    {
        get
        {
            var names = this.Names.Count is 0 ? "none" : string.Join(", ", this.Names);
            return this.OmittedNames is 0 ? names : $"{names} (and {this.OmittedNames} not shown)";
        }
    }

    private static bool IsCapabilityName(string name) => name.Length is > 0 and <= MAX_NAME_LENGTH && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '=' or '-' or '+' or '_');
}