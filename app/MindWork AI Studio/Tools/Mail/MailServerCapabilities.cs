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
/// capability AI Studio could make use of.
/// </remarks>
/// <param name="SupportsIdle">Whether the server reports changes of the open folder on its own (IDLE).</param>
/// <param name="SupportsNotify">Whether the server reports changes of all folders on its own (NOTIFY).</param>
/// <param name="SupportsChangeTracking">Whether the server tells which mails changed since a point it handed out before (CONDSTORE).</param>
/// <param name="SupportsListStatus">Whether the server lists all folders together with how they stand (LIST-STATUS).</param>
/// <param name="SupportsUnselect">Whether a folder can be closed without side effects (UNSELECT).</param>
/// <param name="Names">The names of everything the server offers, sorted, those AI Studio does not know included.</param>
/// <param name="OmittedNames">How many names are not among them, since they look like no capability or there are too many.</param>
internal sealed record MailServerCapabilities(bool SupportsIdle, bool SupportsNotify, bool SupportsChangeTracking, bool SupportsListStatus, bool SupportsUnselect, IReadOnlyList<string> Names, int OmittedNames)
{
    /// <summary>
    /// The longest name which is kept. The longest known ones have about 30 characters.
    /// </summary>
    internal const int MAX_NAME_LENGTH = 50;

    /// <summary>
    /// How many names are kept at most. Servers with many extensions offer about 60.
    /// </summary>
    internal const int MAX_NAMES = 150;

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
            capabilities.Contains(ImapCapability.Idle),
            capabilities.Contains(ImapCapability.Notify),
            capabilities.Contains(ImapCapability.CondStore),
            capabilities.Contains(ImapCapability.ListStatus),
            capabilities.Contains(ImapCapability.Unselect),
            names,
            capabilities.Names.Distinct(StringComparer.OrdinalIgnoreCase).Count() - names.Count);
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