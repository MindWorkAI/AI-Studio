using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Where mails have to change to be as they were before a change.
/// </summary>
/// <param name="Steps">What to do. Each step undoes mails of a single batch.</param>
/// <param name="Settled">The mails which take part in no step.</param>
internal sealed record MailUndoPlan(IReadOnlyList<MailChangeStep> Steps, IReadOnlyList<SettledMailUndo> Settled)
{
    /// <summary>
    /// Where mails lie which change back in the same way.
    /// </summary>
    private sealed record StepKey(string FolderPath, MailChangeAction Action);

    /// <summary>
    /// Works out how mails change back.
    /// </summary>
    /// <remarks>
    /// A moved mail goes back only when it still lies in the folder AI Studio had put it into. Whoever
    /// moved it on since wants it there. A marked mail gets its flags back wherever it lies now, since
    /// they went along with it. Only those flags change which AI Studio had changed.<br/><br/>
    /// The journal knows a mail by its UID, which holds as long as the server does not number the
    /// folder anew. Then, or when the mail went somewhere else, the index tells where it is. It knows
    /// nothing of deleted mails, though, so for them, the UID is all there is.
    /// </remarks>
    /// <param name="batches">What AI Studio had changed, with only those mails which are to change back.</param>
    /// <param name="places">Where these mails lie according to the index. One which is missing lies nowhere.</param>
    /// <param name="folders">The folders in which AI Studio may change mails.</param>
    /// <param name="deletionFolder">The folder into which the undone change put the mails it deleted, or null when it deleted none or the folder is gone.</param>
    public static MailUndoPlan Create(IReadOnlyList<MailChangeBatch> batches, IReadOnlyList<MailPlaces> places, ChangeableMailFolders folders, MailFolderRecord? deletionFolder)
    {
        var steps = new List<MailChangeStep>();
        var settled = new List<SettledMailUndo>();
        var placesById = places.ToDictionary(mail => mail.MailId, StringComparer.Ordinal);
        foreach (var batch in batches)
        {
            var isMove = batch.Action.TargetFolderPath is not null;
            var folderPath = batch.Action.TargetFolderPath ?? batch.FolderPath;
            var areUidsValid = Find(folderPath)?.UidValidity == (isMove ? batch.TargetUidValidity : batch.UidValidity);
            var itemsByStep = new Dictionary<StepKey, List<MailChangeItem>>();
            var takenLocations = new HashSet<MailLocationRecord>();
            foreach (var entry in batch.Mails)
            {
                if (isMove && folders.Find(batch.FolderPath) is null)
                {
                    settled.Add(new(batch.Id, entry, GetReasonWithoutFolder(batch.FolderPath)));
                    continue;
                }

                var mail = placesById.GetValueOrDefault(entry.MailId);
                var knownLocations = (mail?.Locations ?? []).Where(location => (!isMove || location.FolderPath == folderPath) && Find(location.FolderPath) is not null).ToList();
                var notedUid = !areUidsValid ? null : isMove ? entry.NewUid : entry.Uid;
                var notedLocation = knownLocations.Find(location => location.FolderPath == folderPath && location.Uid == notedUid);
                if (notedLocation is null && knownLocations.Count is 0 && notedUid is null)
                {
                    settled.Add(new(batch.Id, entry, Find(folderPath) is null ? GetReasonWithoutFolder(folderPath) : MailChangeResult.NOT_FOUND));
                    continue;
                }

                var action = isMove ? MailChangeAction.MoveTo(batch.FolderPath) : GetActionToRestore(batch.Action, entry);
                if (action is null)
                {
                    settled.Add(new(batch.Id, entry, MailChangeResult.ALREADY_DONE));
                    continue;
                }

                List<MailLocationRecord> locations = notedLocation is not null
                    ? [notedLocation]
                    : knownLocations.Count > 0 ? knownLocations : [new(folderPath, notedUid!.Value, default)];

                // A mail may have lain twice in the same folder, so that two entries lead to the same places:
                var newLocations = locations.Where(takenLocations.Add).ToList();
                if (newLocations.Count is 0)
                    settled.Add(new(batch.Id, entry, MailChangeResult.ALREADY_DONE));

                foreach (var location in newLocations)
                {
                    var key = new StepKey(location.FolderPath, action);
                    if (!itemsByStep.TryGetValue(key, out var items))
                        itemsByStep[key] = items = [];

                    items.Add(new(entry.MailId, location.Uid) { ReceivedAtUtc = mail?.ReceivedAtUtc, IsIndexed = knownLocations.Count > 0, UndoesUid = entry.Uid });
                }
            }

            steps.AddRange(itemsByStep.Select(step => new MailChangeStep(step.Key.FolderPath, Find(step.Key.FolderPath)!.UidValidity, step.Key.Action, step.Value, batch.Id)));
        }

        return new(steps, settled);

        MailFolderRecord? Find(string path) => folders.Find(path) ?? (deletionFolder?.Path == path ? deletionFolder : null);

        MailChangeResult GetReasonWithoutFolder(string path) => folders.IsOffLimits(path) ? MailChangeResult.OUTSIDE_ROOT : MailChangeResult.FOLDER_MISSING;
    }

    /// <summary>
    /// Finds out which flags of a mail to set back.
    /// </summary>
    /// <returns>The action, or null when the mail had these flags before.</returns>
    private static MailChangeAction? GetActionToRestore(MailChangeAction action, MailChangeEntry entry)
    {
        bool? setSeen = action.SetSeen is { } isSeen && isSeen != entry.WasSeen ? entry.WasSeen : null;
        bool? setFlagged = action.SetFlagged is { } isFlagged && isFlagged != entry.WasFlagged ? entry.WasFlagged : null;
        return setSeen is null && setFlagged is null ? null : MailChangeAction.Mark(setSeen, setFlagged);
    }
}