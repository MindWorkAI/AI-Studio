using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Databases.IndexStore;

public sealed partial class NoIndexStoreClient
{
    public override Task<IReadOnlyList<MailPlaces>> GetMailPlacesAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, CancellationToken token) => Task.FromResult<IReadOnlyList<MailPlaces>>([]);

    public override Task<IReadOnlySet<string>> GetKnownMailIdsAsync(string dataSourceId, IReadOnlyCollection<string> mailIds, CancellationToken token) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal));

    public override Task MoveMailLocationsAsync(string dataSourceId, string sourceFolderPath, string targetFolderPath, IReadOnlyDictionary<long, long> newUids, CancellationToken token) => Task.CompletedTask;

    public override Task RenameMailFolderAsync(IReadOnlyCollection<string> dataSourceIds, MailFolderRename rename, CancellationToken token) => Task.CompletedTask;
}