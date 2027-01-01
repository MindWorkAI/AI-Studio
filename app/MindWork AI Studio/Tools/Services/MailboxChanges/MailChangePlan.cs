using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// In which folders mails have to change, as far as the index knows where they lie.
/// </summary>
/// <param name="Steps">What to do, one step per folder.</param>
/// <param name="Settled">The mails which take part in no step, and why.</param>
/// <param name="AlreadyDoneMailIds">The mails which take part in a step, but are already marked that way, according to the index. The server may know better.</param>
internal sealed record MailChangePlan(IReadOnlyList<MailChangeStep> Steps, IReadOnlyDictionary<string, MailChangeResult> Settled, IReadOnlySet<string> AlreadyDoneMailIds)
{
    /// <summary>
    /// Works out where mails have to change.
    /// </summary>
    /// <remarks>
    /// Marking a mail applies wherever it lies. Moving takes it out of one folder only: out of the one the
    /// user picked it from, or else out of the inbox, and out of a virtual folder only when it lies nowhere
    /// else. Copies in other folders were put there on purpose.<br/><br/>
    /// Deleting a mail takes it out of every folder it lies in, or else the AI would still find it; when the
    /// user picked it from certain folders, out of these only. Here as well, a virtual folder counts only when
    /// the mail lies nowhere else: it may show the mail in the folder for deleted mails, too, and taking it
    /// out there would move it once more. Where the mail still lies afterward, the server tells, cf.
    /// MailboxChangeRun, so the plan does not say.
    /// </remarks>
    /// <param name="mailIds">The mails, each once.</param>
    /// <param name="places">Where the mails lie. One which is missing lies nowhere.</param>
    /// <param name="action">What becomes of the mails.</param>
    /// <param name="folders">The folders in which AI Studio may change mails.</param>
    /// <param name="sourceFolderPaths">The folders the user picked the mails from, or null.</param>
    /// <param name="receivedSince">The first day of the period of the mailbox, or null for all mails.</param>
    public static MailChangePlan Create(IReadOnlyCollection<string> mailIds, IReadOnlyList<MailPlaces> places, MailChangeAction action, ChangeableMailFolders folders, IReadOnlyCollection<string>? sourceFolderPaths, DateTimeOffset? receivedSince)
    {
        var itemsByFolder = new Dictionary<string, List<MailChangeItem>>(StringComparer.Ordinal);
        var settled = new Dictionary<string, MailChangeResult>(StringComparer.Ordinal);
        var alreadyDoneMailIds = new HashSet<string>(StringComparer.Ordinal);

        var placesById = places.ToDictionary(mail => mail.MailId, StringComparer.Ordinal);
        foreach (var mailId in mailIds)
        {
            if (!placesById.TryGetValue(mailId, out var mail) || mail.Locations.Count is 0)
            {
                settled[mailId] = MailChangeResult.NOT_FOUND;
                continue;
            }

            var changeableLocations = mail.Locations.Where(location => folders.Find(location.FolderPath) is not null).ToList();
            var locations = action switch
            {
                { IsDeletion: true } => PickSourcesToDeleteFrom(changeableLocations, folders, sourceFolderPaths),
                { TargetFolderPath: { } targetFolderPath } => PickSource(changeableLocations, targetFolderPath, folders, sourceFolderPaths),
                _ => changeableLocations,
            };

            if (locations.Count is 0)
            {
                settled[mailId] = mail.Locations.Any(location => location.FolderPath == action.TargetFolderPath)
                    ? MailChangeResult.ALREADY_DONE
                    : changeableLocations.Count is 0 && mail.Locations.Any(location => folders.IsOffLimits(location.FolderPath)) ? MailChangeResult.OUTSIDE_ROOT : MailChangeResult.NOT_FOUND;

                continue;
            }

            if (locations.All(location => IsFulfilled(location.Flags, action)))
                alreadyDoneMailIds.Add(mailId);

            var leavesIndex = LeavesIndex(mail, locations, action, folders, receivedSince);
            var liesElsewhere = action is { IsDeletion: false, TargetFolderPath: not null } && changeableLocations.Any(location =>
                location.FolderPath != locations[0].FolderPath && location.FolderPath != action.TargetFolderPath && !ChangeableMailFolders.IsVirtual(folders.Find(location.FolderPath)!));

            foreach (var location in locations)
            {
                if (!itemsByFolder.TryGetValue(location.FolderPath, out var items))
                    itemsByFolder[location.FolderPath] = items = [];

                items.Add(new(mailId, location.Uid) { ReceivedAtUtc = mail.ReceivedAtUtc, LeavesIndex = leavesIndex, LiesElsewhere = liesElsewhere });
            }
        }

        // In the order of the folder, so that moved mails keep it, and since a command names a range of mails in a few characters:
        var steps = itemsByFolder.Select(folder => new MailChangeStep(folder.Key, folders.Find(folder.Key)!.UidValidity, action, folder.Value.OrderBy(item => item.Uid).ToList())).ToList();
        return new(steps, settled, alreadyDoneMailIds);
    }

    /// <summary>
    /// Whether the flags of a mail are already as the action wants them. Never so for an action which moves mails.
    /// </summary>
    /// <param name="flags">The flags of the mail.</param>
    /// <param name="action">What becomes of the mail.</param>
    public static bool IsFulfilled(MailFlags flags, MailChangeAction action) =>
        !action.MovesMails && (action.SetSeen ?? flags.IsSeen) == flags.IsSeen && (action.SetFlagged ?? flags.IsFlagged) == flags.IsFlagged;

    /// <summary>
    /// Whether the index holds a mail in a folder: it is recent enough, or flagged, or a draft.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="receivedAtUtc">When the mail arrived, or null when nobody knows.</param>
    /// <param name="isFlagged">Whether the mail is flagged.</param>
    /// <param name="receivedSince">The first day of the period of the mailbox, or null for all mails.</param>
    public static bool BelongsIntoIndex(MailFolderRecord folder, DateTimeOffset? receivedAtUtc, bool isFlagged, DateTimeOffset? receivedSince)
    {
        if (isFlagged || receivedAtUtc is not { } receivedAt || MailFolderSelection.GetReceivedSince(folder.SpecialUse, receivedSince) is not { } since)
            return true;

        // By the day, as the server compares them, cf. ImapMailboxConnector.SearchIndexedMailsAsync:
        return receivedAt.UtcDateTime.Date >= since.UtcDateTime.Date;
    }

    private static List<MailLocationRecord> PickSourcesToDeleteFrom(IReadOnlyList<MailLocationRecord> locations, ChangeableMailFolders folders, IReadOnlyCollection<string>? sourceFolderPaths)
    {
        var sources = locations.Where(location => !ChangeableMailFolders.IsVirtual(folders.Find(location.FolderPath)!) && sourceFolderPaths?.Contains(location.FolderPath) is not false).ToList();
        return sources.Count > 0 ? sources : PickSource(locations, null, folders, sourceFolderPaths);
    }

    private static List<MailLocationRecord> PickSource(IReadOnlyList<MailLocationRecord> locations, string? targetFolderPath, ChangeableMailFolders folders, IReadOnlyCollection<string>? sourceFolderPaths)
    {
        var sourceFolderPath = locations
            .Select(location => location.FolderPath)
            .Where(path => path != targetFolderPath && sourceFolderPaths?.Contains(path) is not false)
            .OrderBy(GetRank)
            .ThenBy(path => path, StringComparer.Ordinal)
            .FirstOrDefault();

        // More than one when the same mail lies twice in that folder:
        return locations.Where(location => location.FolderPath == sourceFolderPath).ToList();

        int GetRank(string path)
        {
            if (path.Equals("INBOX", StringComparison.OrdinalIgnoreCase))
                return 0;

            return ChangeableMailFolders.IsVirtual(folders.Find(path)!) ? 2 : 1;
        }
    }

    private static bool LeavesIndex(MailPlaces mail, IReadOnlyList<MailLocationRecord> changedLocations, MailChangeAction action, ChangeableMailFolders folders, DateTimeOffset? receivedSince)
    {
        if (action.IsDeletion || (!action.MovesMails && action.SetFlagged is not false))
            return false;

        if (mail.Locations.Count > changedLocations.Count)
            return false;

        return action.TargetFolderPath is { } targetFolderPath
            ? folders.Find(targetFolderPath) is { } targetFolder && !BelongsIntoIndex(targetFolder, mail.ReceivedAtUtc, changedLocations[0].Flags.IsFlagged, receivedSince)
            : changedLocations.All(location => !BelongsIntoIndex(folders.Find(location.FolderPath)!, mail.ReceivedAtUtc, false, receivedSince));
    }
}