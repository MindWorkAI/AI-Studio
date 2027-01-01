using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// What the model asked Mark Mails, Move Mails, or Delete Mails to do, before anybody looked into the index.
/// </summary>
/// <param name="Mailboxes">The mailboxes to look for the mails in.</param>
/// <param name="MailIds">Exactly the mails which are supposed to change, or null when the conditions pick them.</param>
/// <param name="Conditions">What the mails have to meet. Without any condition when the model named the mails.</param>
internal sealed record MailChangeCall(IReadOnlyList<DataSourceMailbox> Mailboxes, IReadOnlyList<string>? MailIds, MailConditions Conditions)
{
    /// <summary>
    /// True marks the mails as read, false as unread. Null leaves that as it is.
    /// </summary>
    public bool? SetRead { get; init; }

    /// <summary>
    /// True flags the mails, false removes their flag. Null leaves that as it is.
    /// </summary>
    public bool? SetFlagged { get; init; }

    /// <summary>
    /// The full path of the folder to move the mails into, as the model wrote it, or null to mark or delete them.
    /// </summary>
    public string? TargetFolder { get; init; }

    /// <summary>
    /// Whether the mails go into the folder for deleted mails.
    /// </summary>
    public bool IsDeletion { get; init; }
}