using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// How one folder of a mailbox stood when the last run got through it.
/// </summary>
/// <param name="State">What the server told about the folder before that run opened it.</param>
/// <param name="IndexedMailCount">How many mails of the folder belong into the index, those which cannot be read included.</param>
internal sealed record MailFolderBaseline(MailFolderState State, int IndexedMailCount);