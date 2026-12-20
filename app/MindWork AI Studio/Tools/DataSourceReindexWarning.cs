using System.Text;

using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools;

/// <summary>
/// Asks before an edit makes the prepared documents of data sources useless, and names the data
/// sources which depend on an embedding provider somebody is about to delete.
/// </summary>
/// <remarks>
/// Kept here rather than in the dialogs which ask -- the embedding provider dialog and the two data
/// source dialogs -- so the sentence naming what a rebuild costs cannot drift apart between them.
/// That is the same reason DataSourceRepair sits next to it, and both name the same two costs.
///
/// Nothing is asked when nothing is lost. A data source only reaches the question when the edit
/// really changes its embedding signature and when the index already holds something for it, so
/// renaming an embedding provider or editing a data source nobody has indexed yet stays silent.
/// A new location of a local file or folder has a question of its own, under the same condition of
/// a stored index: the signature stays, but every file which is not found unchanged at the new
/// location is prepared again. When the signature changes as well, only its question is asked,
/// since everything is prepared again anyway.
///
/// A new signature which only names another place for the same model keeps the stored index, when
/// the new embedding provider computes the stored vectors, cf. EmbeddingEquivalenceCheck. So before
/// asking, the data sources for which that is possible are compared with it, and those it keeps are
/// not named. One which could not be compared, e.g. because the server did not answer, is named on
/// its own: the next run compares it again. Deciding stays with that run, after the edit is saved.
/// </remarks>
public static class DataSourceReindexWarning
{
    /// <summary>
    /// How many data sources are named before the rest is only counted.
    /// </summary>
    private const int MAX_NAMED_DATA_SOURCES = 10;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DataSourceReindexWarning).Namespace, nameof(DataSourceReindexWarning));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(DataSourceReindexWarning).Namespace, nameof(DataSourceReindexWarning));

    /// <summary>
    /// Asks before an edited embedding provider is saved.
    /// </summary>
    /// <param name="dialogService">The dialog service to ask with.</param>
    /// <param name="settingsManager">The settings, read for the data sources behind the provider.</param>
    /// <param name="embeddingService">The service which knows what the index holds.</param>
    /// <param name="before">The embedding provider as it is stored.</param>
    /// <param name="after">The embedding provider as it would be stored.</param>
    /// <param name="apiKeyProvisional">The API key the user is entering, for comparing the edited provider with the stored indexes; empty for none.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the edit may be saved.</returns>
    public static async Task<bool> ConfirmEmbeddingProviderChangeAsync(IDialogService dialogService, SettingsManager settingsManager, DataSourceEmbeddingService embeddingService,
        EmbeddingProvider before, EmbeddingProvider after, string apiKeyProvisional, CancellationToken token = default)
    {
        // Nothing was stored under this id, so no data source can point at it:
        if (before == EmbeddingProvider.NONE)
            return true;

        var candidates = GetDataSourcesUsing(settingsManager, before.Id)
            .Where(dataSource => EmbeddingChangeImpact.AffectsStoredIndex(dataSource, before, after))
            .Cast<IDataSourceBase>()
            .ToList();

        if (candidates.Count == 0)
            return true;

        var affected = await embeddingService.GetDataSourcesWithStoredIndexAsync(candidates, token);
        if (affected.Count == 0)
            return true;

        var verdicts = await CompareAsync(dialogService, embeddingService, affected, after, apiKeyProvisional, token);
        return await ConfirmAsync(dialogService, Sort(affected, verdicts), !after.IsSelfHosted);
    }

    /// <summary>
    /// Asks before an edited data source is saved.
    /// </summary>
    /// <param name="dialogService">The dialog service to ask with.</param>
    /// <param name="settingsManager">The settings, read for the embedding provider of the data source.</param>
    /// <param name="embeddingService">The service which knows what the index holds.</param>
    /// <param name="before">The data source as it is stored.</param>
    /// <param name="after">The data source as it would be stored.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the edit may be saved.</returns>
    public static async Task<bool> ConfirmDataSourceChangeAsync(IDialogService dialogService, SettingsManager settingsManager, DataSourceEmbeddingService embeddingService,
        IIndexedDataSource before, IIndexedDataSource after, CancellationToken token = default)
    {
        // Without a provider nothing is embedded at all, so nothing can be lost:
        if (!DataSourceEmbeddingProviders.TryResolve(settingsManager, after, out var afterProvider))
            return true;

        //
        // The provider a data source points at today may be gone -- somebody deleted it, and this
        // edit is how the source is put back to work. Standing in for it with NONE gives a signature
        // of its own, so that edit is asked about as well, which is right: what is stored was made by
        // a provider nobody can reach any more.
        //
        DataSourceEmbeddingProviders.TryResolve(settingsManager, before, out var resolvedBeforeProvider);
        var beforeProvider = resolvedBeforeProvider ?? EmbeddingProvider.NONE;

        // Everything is prepared again, wherever the files are, so this question covers a new location as well:
        if (EmbeddingChangeImpact.AffectsStoredIndex(before, beforeProvider, after, afterProvider))
        {
            var affected = await embeddingService.GetDataSourcesWithStoredIndexAsync([after], token);
            if (affected.Count == 0)
                return true;

            //
            // Compared with the stored index alone, so this works for a provider which was deleted
            // as well: the same model at another place keeps what is stored.
            //
            var verdicts = await CompareAsync(dialogService, embeddingService, affected, afterProvider, null, token);
            return await ConfirmAsync(dialogService, Sort(affected, verdicts), !afterProvider.IsSelfHosted);
        }

        if (!HasLocationChanged(before, after))
            return true;

        var indexed = await embeddingService.GetDataSourcesWithStoredIndexAsync([after], token);
        return indexed.Count == 0 || await ConfirmNewLocationAsync(dialogService, !afterProvider.IsSelfHosted, after.AreUpdatesPaused);
    }

    private static bool HasLocationChanged(IIndexedDataSource before, IIndexedDataSource after) => (before, after) switch
    {
        (DataSourceLocalDirectory oldFolder, DataSourceLocalDirectory newFolder) => !string.Equals(oldFolder.Path, newFolder.Path, StringComparison.Ordinal),
        (DataSourceLocalFile oldFile, DataSourceLocalFile newFile) => !string.Equals(oldFile.FilePath, newFile.FilePath, StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>
    /// Asks before a local file or folder with a stored index is saved with a new location.
    /// </summary>
    /// <remarks>
    /// The conditions for keeping a file are the ones FileSourceIndexer.FindRelocatedFile checks.
    /// </remarks>
    /// <param name="dialogService">The dialog service to ask with.</param>
    /// <param name="usesCloudEmbedding">Whether preparing a file again costs money.</param>
    /// <param name="areUpdatesPaused">Whether the updates of the data source are paused, which puts all of it off until they are resumed.</param>
    /// <returns>True when the edit may be saved.</returns>
    private static async Task<bool> ConfirmNewLocationAsync(IDialogService dialogService, bool usesCloudEmbedding, bool areUpdatesPaused)
    {
        var body = new StringBuilder();
        body.AppendLineLF(TB("AI Studio keeps what it has already prepared for every file it finds unchanged at the new location, that is, of the same type and with the same size and modification time. In a folder, such a file also has to keep its name and the subfolder it is in."));
        body.AppendLineLF();
        body.AppendLineLF(TA("Every other file goes to your embedding provider once more, which takes a while with many files. Files missing at the new location are removed from the index, while your files on disk stay as they are."));

        if (usesCloudEmbedding)
        {
            body.AppendLineLF();
            body.AppendLineLF(TA("Your embedding provider runs in the cloud, so preparing files again costs money."));
        }

        if (areUpdatesPaused)
        {
            body.AppendLineLF();
            body.AppendLineLF(TA("The updates of this data source are paused, so all of this happens only once you resume them."));
        }

        body.AppendLineLF();
        body.AppendLineLF(TA("Do you want to apply this change anyway?"));

        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.MarkdownBody, body.ToString() },
        };

        var dialogReference = await dialogService.ShowAsync<ConfirmDialog>(TB("New Location for This Data Source"), dialogParameters, Dialogs.DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is not null && !dialogResult.Canceled;
    }

    /// <summary>
    /// Names the data sources which would lose their embedding provider, for the deletion question.
    /// </summary>
    /// <remarks>
    /// Deleting is the one case where nothing prepared is thrown away: the documents stay where they
    /// are, but nothing can reach them by meaning any more, and nothing new can be prepared either.
    /// The names come from the same place as the ones in the questions above so that both lists read
    /// alike, which is also why this returns the text instead of asking on its own -- the deletion
    /// question has more to say than this.
    ///
    /// Every data source pointing at the provider is named, prepared or not. A source which was never
    /// indexed loses just as much: it can no longer be prepared at all.
    /// </remarks>
    /// <param name="settingsManager">The settings holding the data sources.</param>
    /// <param name="embeddingProvider">The embedding provider which is about to be deleted.</param>
    /// <returns>The Markdown text, or an empty string when no data source uses that provider.</returns>
    public static string DescribeDataSourcesLosingTheirProvider(SettingsManager settingsManager, EmbeddingProvider embeddingProvider)
    {
        if (embeddingProvider == EmbeddingProvider.NONE)
            return string.Empty;

        var affected = GetDataSourcesUsing(settingsManager, embeddingProvider.Id).Cast<IDataSourceBase>().ToList();
        if (affected.Count == 0)
            return string.Empty;

        var body = new StringBuilder();

        // Counted rather than put into a plural form: the I18N has no mechanism for one.
        body.AppendLineLF(string.Format(TB("These data sources are set up with this embedding provider ({0}):"), affected.Count.CompactCount()));
        body.AppendLineLF();
        body.AppendLineLF(FormatDataSourceNames(affected));
        body.AppendLineLF();
        body.AppendLineLF(TA("They keep answering keyword searches, but searching them by meaning stops working, and no further documents can be prepared for them. Should you set them up with another embedding provider later, the documents already prepared stay only when it runs the same model and computes the same digital fingerprints (vectors). Otherwise, everything is prepared again."));

        return body.ToString();
    }

    /// <summary>
    /// The data sources and mailboxes which are indexed with a given embedding provider.
    /// </summary>
    /// <param name="settingsManager">The settings holding the data sources and the mailboxes.</param>
    /// <param name="embeddingProviderId">The id of the embedding provider.</param>
    /// <returns>The data sources and mailboxes pointing at that embedding provider.</returns>
    private static IReadOnlyList<IIndexedDataSource> GetDataSourcesUsing(SettingsManager settingsManager, string embeddingProviderId) =>
        settingsManager.ConfigurationData.DataSources
            .OfType<IInternalDataSource>()
            .Concat(settingsManager.ConfigurationData.Mailboxes.Cast<IIndexedDataSource>())
            .Where(dataSource => embeddingProviderId.Equals(dataSource.EmbeddingId, StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>
    /// Names data sources as a Markdown list, counting the rest when there are too many to name.
    /// </summary>
    /// <param name="dataSources">The data sources to name.</param>
    /// <returns>The Markdown list.</returns>
    private static string FormatDataSourceNames(IReadOnlyList<IDataSourceBase> dataSources)
    {
        var names = dataSources
            .Select(dataSource => dataSource.Name)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var lines = names.Take(MAX_NAMED_DATA_SOURCES).Select(name => $"- {name}").ToList();
        if (names.Count > MAX_NAMED_DATA_SOURCES)
            lines.Add($"- {string.Format(TB("and {0} more."), (names.Count - MAX_NAMED_DATA_SOURCES).CompactCount())}");

        return string.Join('\n', lines);
    }

    /// <summary>
    /// Compares the stored indexes of data sources with the embedding provider they would use, while the user waits.
    /// </summary>
    /// <remarks>
    /// Shows a dialog only when a data source can be compared at all, cf.
    /// DataSourceEmbeddingService.GetComparableDataSourcesAsync. A dialog which closes without an
    /// answer leaves every one of them as not compared.
    /// </remarks>
    /// <param name="dialogService">The dialog service to show the progress with.</param>
    /// <param name="embeddingService">The service which compares.</param>
    /// <param name="affected">The data sources with a stored index which the edit concerns.</param>
    /// <param name="embeddingProvider">The embedding provider they would use.</param>
    /// <param name="apiKeyProvisional">The API key the user is entering, or null for the stored one.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The verdict for every data source which was a candidate for the comparison, by id.</returns>
    private static async Task<IReadOnlyDictionary<string, EmbeddingEquivalenceVerdict>> CompareAsync(IDialogService dialogService, DataSourceEmbeddingService embeddingService,
        IReadOnlyList<IDataSourceBase> affected, EmbeddingProvider embeddingProvider, string? apiKeyProvisional, CancellationToken token)
    {
        var comparable = await embeddingService.GetComparableDataSourcesAsync(affected, embeddingProvider, token);
        if (comparable.Count == 0)
            return new Dictionary<string, EmbeddingEquivalenceVerdict>();

        var dialogParameters = new DialogParameters<EmbeddingComparisonDialog>
        {
            { x => x.DataSources, comparable },
            { x => x.EmbeddingProvider, embeddingProvider },
            { x => x.APIKeyProvisional, apiKeyProvisional },
        };

        var dialogReference = await dialogService.ShowAsync<EmbeddingComparisonDialog>(TB("Comparing the Embedding Provider"), dialogParameters, Dialogs.DialogOptions.BLOCKING_FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult?.Data is IReadOnlyDictionary<string, EmbeddingEquivalenceVerdict> verdicts)
            return verdicts;

        return comparable.ToDictionary(dataSource => dataSource.Id, _ => EmbeddingEquivalenceVerdict.UNAVAILABLE, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sorts the data sources an edit concerns by what becomes of their stored index.
    /// </summary>
    /// <remarks>
    /// A data source whose stored vectors the new embedding provider computes is left out: nothing is
    /// lost, and nothing is asked. One which could not be compared is named on its own, since the next
    /// run compares it again and may keep everything. Every other one loses its prepared documents,
    /// whether a comparison found other vectors or none was possible, e.g. because the chunks would be
    /// cut differently.
    /// </remarks>
    /// <param name="affected">The data sources with a stored index which the edit concerns.</param>
    /// <param name="verdicts">The verdicts of the comparison by id, for the data sources which were candidates for it.</param>
    /// <returns>What becomes of their stored indexes.</returns>
    internal static StoredIndexOutlook Sort(IReadOnlyList<IDataSourceBase> affected, IReadOnlyDictionary<string, EmbeddingEquivalenceVerdict> verdicts)
    {
        var lost = new List<IDataSourceBase>(affected.Count);
        var uncompared = new List<IDataSourceBase>();
        var lostAfterComparison = 0;
        foreach (var dataSource in affected)
        {
            if (!verdicts.TryGetValue(dataSource.Id, out var verdict))
            {
                lost.Add(dataSource);
                continue;
            }

            switch (verdict)
            {
                case EmbeddingEquivalenceVerdict.EQUIVALENT:
                    break;

                case EmbeddingEquivalenceVerdict.DIFFERENT:
                    lost.Add(dataSource);
                    lostAfterComparison++;
                    break;

                case EmbeddingEquivalenceVerdict.UNAVAILABLE:
                default:
                    uncompared.Add(dataSource);
                    break;
            }
        }

        return new StoredIndexOutlook(lost, uncompared, lostAfterComparison);
    }

    /// <summary>
    /// Writes the question before an edit which costs or may cost prepared documents.
    /// </summary>
    /// <param name="outlook">What becomes of the stored indexes, cf. Sort.</param>
    /// <param name="usesCloudEmbedding">Whether preparing documents again costs money.</param>
    /// <returns>The Markdown text of the question.</returns>
    internal static string BuildQuestion(StoredIndexOutlook outlook, bool usesCloudEmbedding)
    {
        var body = new StringBuilder();
        if (outlook.Lost.Count > 0)
        {
            // Counted rather than put into a plural form: the I18N has no mechanism for one.
            body.AppendLineLF(string.Format(TB("This change makes the prepared documents of the following data sources unusable ({0}):"), outlook.Lost.Count.CompactCount()));
            body.AppendLineLF();
            body.AppendLineLF(FormatDataSourceNames(outlook.Lost));
            body.AppendLineLF();
            body.AppendLineLF(TA("Everything prepared for them is thrown away, and every one of their documents goes to your embedding provider once more. With a large data source, this takes a while."));

            if (outlook.LostAfterComparison > 0)
            {
                body.AppendLineLF();
                body.AppendLineLF(string.Format(TB("For {0} of them, AI Studio compared the embedding provider with what is stored. It computes other digital fingerprints (vectors), so their prepared documents cannot be kept."), outlook.LostAfterComparison.CompactCount()));
            }
        }

        if (outlook.Uncompared.Count > 0)
        {
            if (body.Length > 0)
                body.AppendLineLF();

            body.AppendLineLF(string.Format(TB("AI Studio could not compare the embedding provider with what is stored for the following data sources ({0}):"), outlook.Uncompared.Count.CompactCount()));
            body.AppendLineLF();
            body.AppendLineLF(FormatDataSourceNames(outlook.Uncompared));
            body.AppendLineLF();
            body.AppendLineLF(TA("AI Studio compares again before it prepares their documents next time. If the embedding provider computes the same digital fingerprints (vectors) as those stored, everything prepared for them stays. Otherwise, it is thrown away, and every one of their documents goes to your embedding provider once more. Until the comparison succeeds, these data sources cannot be searched."));
        }

        if (usesCloudEmbedding)
        {
            body.AppendLineLF();
            body.AppendLineLF(TA("Your embedding provider runs in the cloud, so preparing everything again costs money."));
        }

        //
        // Searching such a data source stops right away, though, cf. DataSourceLocalRetrievalService:
        // what its index holds no longer matches its embedding, and nothing rebuilds it before the
        // user resumes the updates.
        //
        if (outlook.Lost.Concat(outlook.Uncompared).OfType<IIndexedDataSource>().Any(dataSource => dataSource.AreUpdatesPaused))
        {
            body.AppendLineLF();
            body.AppendLineLF(TA("Where the updates of a data source are paused, its documents are prepared again only once you resume them. Until then, that data source cannot be searched."));
        }

        body.AppendLineLF();
        body.AppendLineLF(TA("Do you want to apply this change anyway?"));
        return body.ToString();
    }

    private static async Task<bool> ConfirmAsync(IDialogService dialogService, StoredIndexOutlook outlook, bool usesCloudEmbedding)
    {
        if (outlook.AsksNothing)
            return true;

        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.MarkdownBody, BuildQuestion(outlook, usesCloudEmbedding) },
        };

        var title = outlook.Lost.Count > 0 ? TB("Documents Will Be Prepared Again") : TB("Documents May Be Prepared Again");
        var dialogReference = await dialogService.ShowAsync<ConfirmDialog>(title, dialogParameters, Dialogs.DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is not null && !dialogResult.Canceled;
    }
}
