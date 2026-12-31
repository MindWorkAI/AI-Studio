namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// What becomes of mails: either their flags change, or they move into another folder.
/// </summary>
public sealed record MailChangeAction
{
    /// <summary>
    /// Whether the mails count as read from now on, or null when that stays as it is.
    /// </summary>
    public bool? SetSeen { get; private init; }

    /// <summary>
    /// Whether the mails are flagged from now on, or null when that stays as it is.
    /// </summary>
    public bool? SetFlagged { get; private init; }

    /// <summary>
    /// The full path of the folder the mails move into, or null when they stay where they are.
    /// </summary>
    public string? TargetFolderPath { get; private init; }

    /// <summary>
    /// Changes the flags of mails.
    /// </summary>
    /// <param name="setSeen">Whether they count as read from now on, or null to leave that as it is.</param>
    /// <param name="setFlagged">Whether they are flagged from now on, or null to leave that as it is.</param>
    /// <exception cref="ArgumentException">Both are null, so nothing would change.</exception>
    public static MailChangeAction Mark(bool? setSeen, bool? setFlagged)
    {
        if (setSeen is null && setFlagged is null)
            throw new ArgumentException("Marking mails has to change at least one of their flags.", nameof(setSeen));

        return new() { SetSeen = setSeen, SetFlagged = setFlagged };
    }

    /// <summary>
    /// Moves mails into another folder.
    /// </summary>
    /// <param name="targetFolderPath">The full path of the folder.</param>
    public static MailChangeAction MoveTo(string targetFolderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFolderPath);
        return new() { TargetFolderPath = targetFolderPath };
    }
}