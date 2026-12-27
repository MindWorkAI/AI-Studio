using System.Diagnostics.CodeAnalysis;

using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Tools;

/// <summary>
/// Opens the settings of a data source, and stores what the user changed in them.
/// </summary>
/// <remarks>
/// Kept here rather than in the places which offer it -- the data source table and the background
/// embeddings page, which leads to it when the file or the folder of a data source cannot be
/// reached -- so that saving a data source works the same way everywhere: the settings are stored,
/// and the data source is indexed right after. Mailboxes are kept in a list of their own and have
/// MailboxEditing instead. Pausing and resuming the updates is the exception: it works for every data
/// source which AI Studio indexes itself, mailboxes included, and changes nothing else.
/// </remarks>
public static class DataSourceEditing
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DataSourceEditing).Namespace, nameof(DataSourceEditing));

    /// <summary>
    /// Whether the user may edit a data source.
    /// </summary>
    /// <param name="settingsManager">The settings, which hold the data source.</param>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>False when the data source is gone or managed by the organization.</returns>
    public static bool CanEdit(SettingsManager settingsManager, string dataSourceId) =>
        settingsManager.ConfigurationData.DataSources.Any(dataSource => dataSource.Id == dataSourceId && !dataSource.IsEnterpriseConfiguration);

    /// <summary>
    /// Finds a data source whose updates the user may pause or resume.
    /// </summary>
    /// <param name="settingsManager">The settings, which hold the data source.</param>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="dataSource">The data source as the settings hold it, when the user may pause or resume its updates.</param>
    /// <returns>False when the data source is gone, managed by the organization, or not indexed by AI Studio.</returns>
    public static bool TryGetPausable(SettingsManager settingsManager, string dataSourceId, [NotNullWhen(true)] out IIndexedDataSource? dataSource)
    {
        dataSource = settingsManager.ConfigurationData.DataSources
            .OfType<IIndexedDataSource>()
            .Concat(settingsManager.ConfigurationData.Mailboxes.Cast<IIndexedDataSource>())
            .FirstOrDefault(candidate => candidate.Id == dataSourceId && !candidate.IsEnterpriseConfiguration);

        return dataSource is not null;
    }

    /// <summary>
    /// Lets the user edit a data source, and stores and indexes it when they save.
    /// </summary>
    /// <remarks>
    /// The caller tells the rest of the app that the configuration changed, as the sender of that message.
    /// </remarks>
    /// <param name="dialogService">The dialog service to show the settings with.</param>
    /// <param name="settingsManager">The settings, which hold the data source.</param>
    /// <param name="embeddingService">The service which indexes the data source.</param>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>True when the user saved the data source. False when they cancelled, or the data source is gone or managed by the organization.</returns>
    public static async Task<bool> EditAsync(IDialogService dialogService, SettingsManager settingsManager, DataSourceEmbeddingService embeddingService, string dataSourceId)
    {
        var dataSources = settingsManager.ConfigurationData.DataSources;
        var storedDataSource = dataSources.Find(dataSource => dataSource.Id == dataSourceId);
        if (storedDataSource is null || storedDataSource.IsEnterpriseConfiguration)
            return false;

        IDataSource? editedDataSource = null;
        switch (storedDataSource)
        {
            case DataSourceLocalFile localFile:
                var localFileDialogParameters = new DialogParameters<DataSourceLocalFileDialog>
                {
                    { x => x.IsEditing, true },
                    { x => x.DataSource, localFile },
                };

                var localFileDialogReference = await dialogService.ShowAsync<DataSourceLocalFileDialog>(TB("Edit Local File Data Source"), localFileDialogParameters, DialogOptions.FULLSCREEN);
                var localFileDialogResult = await localFileDialogReference.Result;
                if (localFileDialogResult is null || localFileDialogResult.Canceled)
                    return false;

                editedDataSource = (DataSourceLocalFile)localFileDialogResult.Data!;
                break;

            case DataSourceLocalDirectory localDirectory:
                var localDirectoryDialogParameters = new DialogParameters<DataSourceLocalDirectoryDialog>
                {
                    { x => x.IsEditing, true },
                    { x => x.DataSource, localDirectory },
                };

                var localDirectoryDialogReference = await dialogService.ShowAsync<DataSourceLocalDirectoryDialog>(TB("Edit Local Directory Data Source"), localDirectoryDialogParameters, DialogOptions.FULLSCREEN);
                var localDirectoryDialogResult = await localDirectoryDialogReference.Result;
                if (localDirectoryDialogResult is null || localDirectoryDialogResult.Canceled)
                    return false;

                editedDataSource = (DataSourceLocalDirectory)localDirectoryDialogResult.Data!;
                break;

            case DataSourceERI_V1 eriDataSource:
                var eriDialogParameters = new DialogParameters<DataSourceERI_V1Dialog>
                {
                    { x => x.IsEditing, true },
                    { x => x.DataSource, eriDataSource },
                };

                var eriDialogReference = await dialogService.ShowAsync<DataSourceERI_V1Dialog>(TB("Edit ERI v1 Data Source"), eriDialogParameters, DialogOptions.FULLSCREEN);
                var eriDialogResult = await eriDialogReference.Result;
                if (eriDialogResult is null || eriDialogResult.Canceled)
                    return false;

                editedDataSource = (DataSourceERI_V1)eriDialogResult.Data!;
                break;
        }

        if (editedDataSource is null)
            return false;

        // Found anew, since the list may have changed while the dialog was open:
        var position = dataSources.IndexOf(storedDataSource);
        if (position < 0)
            return false;

        dataSources[position] = editedDataSource;

        await settingsManager.StoreSettings();
        await embeddingService.QueueDataSourceAsync(editedDataSource);
        return true;
    }

    /// <summary>
    /// Pauses or resumes the updates of a data source which AI Studio indexes itself, a mailbox included.
    /// </summary>
    /// <remarks>
    /// Pausing stops whatever runs for the data source right away, and resuming looks for what changed
    /// in the meantime, cf. DataSourceEmbeddingService.QueueDataSourceAsync. A data source which is
    /// paused already keeps the time since when. The caller tells the rest of the app that the
    /// configuration changed, as the sender of that message.
    /// </remarks>
    /// <param name="settingsManager">The settings, which hold the data source.</param>
    /// <param name="embeddingService">The service which indexes the data source.</param>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="paused">True to pause the updates, false to resume them.</param>
    /// <returns>True when the settings changed. False when the data source is gone, managed by the organization, or not indexed by AI Studio.</returns>
    public static async Task<bool> SetUpdatesPausedAsync(SettingsManager settingsManager, DataSourceEmbeddingService embeddingService, string dataSourceId, bool paused)
    {
        IIndexedDataSource changedDataSource;
        var dataSources = settingsManager.ConfigurationData.DataSources;
        var mailboxes = settingsManager.ConfigurationData.Mailboxes;
        var dataSourcePosition = dataSources.FindIndex(dataSource => dataSource.Id == dataSourceId);
        var mailboxPosition = mailboxes.FindIndex(mailbox => mailbox.Id == dataSourceId);
        if (dataSourcePosition >= 0)
        {
            var storedDataSource = dataSources[dataSourcePosition];
            if (storedDataSource.IsEnterpriseConfiguration)
                return false;

            IInternalDataSource? changedInternalDataSource = storedDataSource switch
            {
                DataSourceLocalDirectory localDirectory => localDirectory with { UpdatesPausedSinceUtc = GetUpdatesPausedSince(localDirectory.UpdatesPausedSinceUtc, paused) },
                DataSourceLocalFile localFile => localFile with { UpdatesPausedSinceUtc = GetUpdatesPausedSince(localFile.UpdatesPausedSinceUtc, paused) },
                _ => null,
            };

            if (changedInternalDataSource is null)
                return false;

            dataSources[dataSourcePosition] = changedInternalDataSource;
            changedDataSource = changedInternalDataSource;
        }
        else if (mailboxPosition >= 0)
        {
            var storedMailbox = mailboxes[mailboxPosition];
            if (storedMailbox.IsEnterpriseConfiguration)
                return false;

            var changedMailbox = storedMailbox with { UpdatesPausedSinceUtc = GetUpdatesPausedSince(storedMailbox.UpdatesPausedSinceUtc, paused) };
            mailboxes[mailboxPosition] = changedMailbox;
            changedDataSource = changedMailbox;
        }
        else
            return false;

        await settingsManager.StoreSettings();
        await embeddingService.QueueDataSourceAsync(changedDataSource);
        return true;
    }

    /// <summary>
    /// Since when the updates of a data source are paused once the user chose.
    /// </summary>
    /// <param name="storedPausedSinceUtc">Since when the settings say the updates are paused, or null while they run.</param>
    /// <param name="paused">Whether the user chose to pause the updates.</param>
    /// <returns>The time to store, which stays as it was for a data source paused already, or null when the updates run.</returns>
    public static DateTimeOffset? GetUpdatesPausedSince(DateTimeOffset? storedPausedSinceUtc, bool paused) => paused
        ? storedPausedSinceUtc ?? DateTimeOffset.UtcNow
        : null;
}