namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// How often an address appears in the mails of a mailbox, together with one of the names it appears with.
/// </summary>
/// <param name="Address">The address, in the case in which the mails write it.</param>
/// <param name="DisplayName">The name next to the address, or empty.</param>
/// <param name="SentTo">How often the user sent a mail to the address.</param>
/// <param name="ReceivedFrom">How many mails the user received from the address.</param>
/// <param name="SentFrom">How many mails the user sent from the address, which then is their own.</param>
public sealed record MailAddressUse(string Address, string DisplayName, long SentTo, long ReceivedFrom, long SentFrom);