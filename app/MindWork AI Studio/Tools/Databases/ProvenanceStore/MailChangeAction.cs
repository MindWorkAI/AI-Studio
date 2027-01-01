namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// What becomes of mails: either their flags change, or they move into another folder. Deleting them means moving them, too.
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
    /// Whether the mails move because the user wants them deleted. The target folder is then the one for deleted mails, or null while nobody asked the server for it yet.
    /// </summary>
    public bool IsDeletion { get; private init; }

    /// <summary>
    /// Whether the mails go into another folder, rather than get other flags.
    /// </summary>
    public bool MovesMails => this.IsDeletion || this.TargetFolderPath is not null;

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

    /// <summary>
    /// Deletes mails, i.e., moves them into the folder for deleted mails, which only the server can tell, cf. MailDeletionFolder.
    /// </summary>
    public static MailChangeAction Delete() => new() { IsDeletion = true };

    /// <summary>
    /// Deletes mails, i.e., moves them into the folder for deleted mails.
    /// </summary>
    /// <param name="deletionFolderPath">The full path of the folder for deleted mails.</param>
    public static MailChangeAction DeleteInto(string deletionFolderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deletionFolderPath);
        return new() { IsDeletion = true, TargetFolderPath = deletionFolderPath };
    }
}