using AIStudio.Tools.Mail;

using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tools.Databases.IndexStore;

public sealed partial class SqliteIndexStoreClientImplementation
{
    public override async Task<IReadOnlyList<MailPlaces>> GetMailPlacesAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, CancellationToken token)
    {
        await using var context = this.CreateContext();
        var places = new Dictionary<string, MailPlaces>(StringComparer.Ordinal);
        foreach (var mailIdBatch in mailIds.Distinct(StringComparer.Ordinal).Chunk(CHUNK_UPSERT_BATCH_SIZE))
        {
            var receivedTimes = await context.MailMessages
                .AsNoTracking()
                .Where(mail => mail.DataSourceId == dataSourceId && mail.OrphanedAtUtc == null && mailIdBatch.Contains(mail.ParentFileId))
                .Select(mail => new { mail.ParentFileId, mail.ReceivedAtUtc })
                .ToListAsync(token);

            var foundIds = receivedTimes.Select(mail => mail.ParentFileId).ToArray();
            var locations = (await context.MailLocations
                    .AsNoTracking()
                    .Where(location => foundIds.Contains(location.ParentFileId))
                    .Select(location => new { location.ParentFileId, location.Folder!.Path, location.Uid, location.IsSeen, location.IsFlagged, location.IsAnswered })
                    .ToListAsync(token))
                .ToLookup(location => location.ParentFileId, StringComparer.Ordinal);

            foreach (var mail in receivedTimes)
                places[mail.ParentFileId] = new(mail.ParentFileId, mail.ReceivedAtUtc, locations[mail.ParentFileId]
                    .OrderBy(location => location.Path, StringComparer.Ordinal)
                    .ThenBy(location => location.Uid)
                    .Select(location => new MailLocationRecord(location.Path, location.Uid, new MailFlags(location.IsSeen, location.IsFlagged, location.IsAnswered)))
                    .ToList());
        }

        return mailIds.Distinct(StringComparer.Ordinal).Where(places.ContainsKey).Select(mailId => places[mailId]).ToList();
    }

    public override async Task<IReadOnlySet<string>> GetKnownMailIdsAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, CancellationToken token)
    {
        await using var context = this.CreateContext();
        var knownIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mailIdBatch in mailIds.Distinct(StringComparer.Ordinal).Chunk(CHUNK_UPSERT_BATCH_SIZE))
            knownIds.UnionWith(await context.MailMessages
                .AsNoTracking()
                .Where(mail => mail.DataSourceId == dataSourceId && mailIdBatch.Contains(mail.ParentFileId))
                .Select(mail => mail.ParentFileId)
                .ToListAsync(token));

        return knownIds;
    }

    public override async Task MoveMailLocationsAsync(string dataSourceId, string sourceFolderPath, string targetFolderPath, IReadOnlyDictionary<long, long> newUids, CancellationToken token)
    {
        // Two mails of one folder could swap their UIDs then, which no server ever does:
        if (string.Equals(sourceFolderPath, targetFolderPath, StringComparison.Ordinal))
            throw new ArgumentException("Mails can only be moved into another folder.", nameof(targetFolderPath));

        if (newUids.Count == 0)
            return;

        await using var context = this.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(token);

        // As in GetMailFolderIdsAsync, the message names neither the folder nor the mailbox:
        if (await FindMailFolderIdAsync(context, dataSourceId, targetFolderPath, token) is not { } targetFolderId)
            throw new InvalidOperationException("Mails were moved into a folder the index does not hold for their mailbox. A folder has to be stored before the mails in it.");

        if (await FindMailFolderIdAsync(context, dataSourceId, sourceFolderPath, token) is not { } sourceFolderId)
            return;

        foreach (var oldUidBatch in newUids.Keys.Chunk(CHUNK_UPSERT_BATCH_SIZE))
        {
            var movedLocations = await context.MailLocations
                .Where(location => location.FolderId == sourceFolderId && oldUidBatch.Contains(location.Uid))
                .ToListAsync(token);

            var newUidBatch = movedLocations.Select(location => newUids[location.Uid]).ToArray();
            await DropMailLocationsAsync(context, context.MailLocations.Where(location => location.FolderId == targetFolderId && newUidBatch.Contains(location.Uid)), token);

            foreach (var location in movedLocations)
            {
                location.FolderId = targetFolderId;
                location.Uid = newUids[location.Uid];
            }

            await context.SaveChangesAsync(token);
            context.ChangeTracker.Clear();
        }

        await transaction.CommitAsync(token);
    }

    public override async Task RenameMailFolderAsync(IReadOnlyCollection<string> dataSourceIds, MailFolderRename rename, CancellationToken token)
    {
        await using var context = this.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(token);

        foreach (var dataSourceId in dataSourceIds.Distinct(StringComparer.Ordinal))
        {
            var folders = await context.MailFolders.Where(folder => folder.DataSourceId == dataSourceId).ToListAsync(token);
            var renamedFolders = folders.Where(folder => rename.Affects(folder.Path)).ToList();
            var newPaths = renamedFolders.Select(folder => rename.GetNewPath(folder.Path)).ToHashSet(StringComparer.Ordinal);

            // The server never has two folders of the same path, and neither does the index:
            foreach (var goneFolder in folders.Except(renamedFolders).Where(folder => newPaths.Contains(folder.Path)))
            {
                await DropMailLocationsAsync(context, context.MailLocations.Where(location => location.FolderId == goneFolder.Id), token);
                await context.MailFolders.Where(folder => folder.Id == goneFolder.Id).ExecuteDeleteAsync(token);
            }

            foreach (var folder in renamedFolders)
                folder.Path = rename.GetNewPath(folder.Path);

            await context.SaveChangesAsync(token);
            context.ChangeTracker.Clear();
        }

        await transaction.CommitAsync(token);
    }
}