namespace AIStudio.Tools.Mail;

/// <summary>
/// Where the mails went which the server was asked to move.
/// </summary>
/// <remarks>
/// It holds only what the server told. A mail which is missing may have been gone before, may still
/// lie where it was, or may have moved without a word, so ask how both folders stand.
/// </remarks>
/// <param name="NewUids">The UID of each mail in its new folder, by the UID it had in the old one.</param>
/// <param name="TargetUidValidity">The UIDVALIDITY the new UIDs belong to, or null when the server told none of them.</param>
public sealed record MailMoveResult(IReadOnlyDictionary<long, long> NewUids, long? TargetUidValidity);