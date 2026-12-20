using System.Globalization;

using AIStudio.Components;
using AIStudio.Dialogs.Settings;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Pages;

public partial class Embeddings : MSGComponentBase
{
    private static readonly int[] PAGE_SIZE_OPTIONS = [10, 25, 50, 100];

    [Inject]
    private DataSourceEmbeddingService DataSourceEmbeddingService { get; init; } = null!;

    [Inject]
    private NavigationManager NavigationManager { get; init; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private ILogger<Embeddings> Logger { get; init; } = null!;

    private IReadOnlyList<DataSourceEmbeddingStatus> Statuses { get; set; } = [];

    private string? expandedDataSourceId;
    private bool userChoseExpansion;

    /// <remarks>
    /// The language of AI Studio is chosen in its settings and does not move the thread's culture
    /// along with it. Without this, a German reading a German page would find a file count written
    /// with English separators.
    /// </remarks>
    private CultureInfo currentCulture = CultureInfo.InvariantCulture;

    /// <remarks>
    /// The sums above every data source count files and mails alike, which is why their chips name
    /// neither.
    /// </remarks>
    private int TotalIndexedDocuments => this.Statuses.Sum(status => status.IndexedDocuments);

    private int TotalPendingDocuments => this.Statuses.Sum(status => Math.Max(0, status.TotalDocuments - status.IndexedDocuments - status.FailedDocuments - status.SkippedDocuments));

    private int TotalFailedDocuments => this.Statuses.Sum(status => status.FailedDocuments);

    private int TotalPermanentlySkippedDocuments => this.Statuses.Sum(status => status.PermanentlySkippedDocuments);

    private bool AreMailboxesEnabled => PreviewFeatures.PRE_MAILBOXES_2026.IsEnabled(this.SettingsManager);

    /// <remarks>
    /// Says nothing while there is no pause between the steps, which is the default.
    /// </remarks>
    private string PauseBetweenStepsText
    {
        get
        {
            var pause = this.SettingsManager.ConfigurationData.App.DataSourceIndexing.EffectivePauseRange;
            if (pause.IsNone)
                return string.Empty;

            return pause.MinimumSeconds == pause.MaximumSeconds
                ? string.Format(T("Between two steps, AI Studio pauses for {0} seconds, to spare an embedding server which many people share."), pause.MaximumSeconds)
                : string.Format(T("Between two steps, AI Studio pauses for {0} to {1} seconds, to spare an embedding server which many people share."), pause.MinimumSeconds, pause.MaximumSeconds);
        }
    }

    /// <remarks>
    /// The chips above count documents, which says nothing about how far the list of data sources
    /// itself has come. While several of them wait their turn, this is the one line saying so. With a
    /// single data source there is nothing to say: its own row already tells the whole story.
    /// </remarks>
    private bool IsWorkingThroughDataSources => this.Statuses.Count > 1 && this.Statuses.Any(status => status.State is DataSourceEmbeddingState.RUNNING or DataSourceEmbeddingState.QUEUED);

    /// <remarks>
    /// The one being worked on is the one after those which are done. A data source which needs
    /// attention counts as done here: nothing is going to happen to it during this pass. So does one
    /// whose updates are paused.
    /// </remarks>
    private int CurrentDataSourceNumber => Math.Min(this.Statuses.Count, this.Statuses.Count(status => status.State is DataSourceEmbeddingState.COMPLETED or DataSourceEmbeddingState.FAILED or DataSourceEmbeddingState.PAUSED) + 1);

    protected override async Task OnInitializedAsync()
    {
        //
        // This page belongs to the local RAG preview feature. Unlike the other preview pages, it
        // has a route of its own, so it can be reached by typing the address even while the feature
        // is switched off. There is nothing to show in that case.
        //
        if (!PreviewFeatures.PRE_RAG_2024.IsEnabled(this.SettingsManager))
        {
            this.NavigationManager.NavigateTo(Routes.HOME);
            return;
        }

        this.ApplyFilters([], [ Event.RAG_EMBEDDING_STATUS_CHANGED, Event.CONFIGURATION_CHANGED, Event.PLUGINS_RELOADED ]);
        await this.RefreshCulture();
        await base.OnInitializedAsync();
        this.ReloadStatuses();
    }

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        if (triggeredEvent is Event.CONFIGURATION_CHANGED or Event.PLUGINS_RELOADED)
            await this.RefreshCulture();

        if (triggeredEvent is Event.RAG_EMBEDDING_STATUS_CHANGED or Event.CONFIGURATION_CHANGED or Event.PLUGINS_RELOADED)
        {
            this.ReloadStatuses();
            this.StateHasChanged();
        }
    }

    private async Task RefreshCulture()
    {
        var activeLanguagePlugin = await this.SettingsManager.GetActiveLanguagePlugin();
        this.currentCulture = CommonTools.DeriveActiveCultureOrInvariant(activeLanguagePlugin.IETFTag);
    }

    private void ReloadStatuses()
    {
        this.Statuses = this.DataSourceEmbeddingService
            .GetStatuses()
            .OrderBy(status => status.SortOrder)
            .ThenBy(status => status.DataSourceName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        this.UpdateAutoExpansion();
    }

    /// <summary>
    /// Opens the data source which is worth reading, as long as the user has not chosen one.
    /// </summary>
    /// <remarks>
    /// It never closes what is open. A data source which finishes its run while somebody is reading
    /// it would otherwise fold up at the very moment its result becomes interesting. From the first
    /// click on, the page stops rearranging itself at all.
    /// </remarks>
    private void UpdateAutoExpansion()
    {
        if (this.userChoseExpansion)
            return;

        // The list is sorted by state, so the first match is the most pressing one: a running data
        // source before a queued one, and a failed one before a completed one:
        var worthOpening = this.Statuses.FirstOrDefault(IsWorthOpening);
        if (worthOpening is null)
            return;

        this.expandedDataSourceId = worthOpening.DataSourceId;
    }

    /// <remarks>
    /// Whoever opens this page does so because a run is under way or because something went wrong.
    /// Meeting nothing but closed panels would be a step back from the version which showed every
    /// data source at once.
    /// </remarks>
    private static bool IsWorthOpening(DataSourceEmbeddingStatus status) =>
        status.State is DataSourceEmbeddingState.RUNNING or DataSourceEmbeddingState.QUEUED or DataSourceEmbeddingState.FAILED
        || status.Health is not DataSourceEmbeddingHealth.HEALTHY;

    /// <remarks>
    /// MudBlazor keeps track of which panel is open on its own, so this only records the decision.
    /// Both events of a switch arrive, in either order — the one closing the old panel and the one
    /// opening the new one — which is why the closing event only clears what it actually named.
    /// </remarks>
    private void DataSourcePanelExpandedChanged(DataSourceEmbeddingStatus status, bool isExpanded)
    {
        this.userChoseExpansion = true;

        if (isExpanded)
            this.expandedDataSourceId = status.DataSourceId;
        else if (this.expandedDataSourceId == status.DataSourceId)
            this.expandedDataSourceId = null;
    }

    /// <summary>
    /// Opens the data source settings, the same dialog the chat offers next to its data source selection.
    /// </summary>
    /// <remarks>
    /// Nothing is left to do once it closes: the dialog writes the settings itself and publishes
    /// CONFIGURATION_CHANGED, which this page already listens to.
    /// </remarks>
    private async Task OpenDataSourceSettings()
    {
        var dialogParameters = new DialogParameters();
        var dialogReference = await this.DialogService.ShowAsync<SettingsDialogDataSources>(null, dialogParameters, DialogOptions.FULLSCREEN);
        await dialogReference.Result;
    }

    /// <summary>
    /// What the panel of a data source says about its progress through its files or mails.
    /// </summary>
    /// <remarks>
    /// While a file is being worked on, the sentence names that file and how far into it we are.
    /// Counting finished files alone leaves the same sentence standing for hours on a document of
    /// several thousand pages, and a progress which never moves cannot be told apart from one which
    /// is stuck. The total number of blocks is not part of it: the blocks are produced while the
    /// file is read, so nobody knows how many there will be until the file is done.
    ///
    /// Which sentence is shown depends on the file, not on the block. A file has no blocks yet
    /// while it is being read, and hanging the choice on the block number let the line jump back
    /// and forth between two entirely different sentences at every file. Now the beginning of the
    /// sentence stays put and the blocks are appended to it as soon as the first one arrives.
    ///
    /// A mail has no pages: those of its attachments would not say which attachment they are in.
    /// </remarks>
    private string GetProgressText(DataSourceEmbeddingStatus status)
    {
        var isMailbox = IsMailbox(status);
        if (status.State is not DataSourceEmbeddingState.RUNNING || string.IsNullOrWhiteSpace(status.CurrentDocument))
        {
            return isMailbox
                ? string.Format(T("{0} of {1} mails are indexed."), this.FormatNumber(status.IndexedDocuments), this.FormatNumber(status.TotalDocuments))
                : string.Format(T("{0} of {1} files are indexed."), this.FormatNumber(status.IndexedDocuments), this.FormatNumber(status.TotalDocuments));
        }

        //
        // Everything already dealt with, plus the one in hand. Skipped and failed files are part of
        // that: they are behind us in the folder, and leaving them out would let the number fall
        // behind the file whose name is shown right next to it.
        //
        var currentNumber = this.FormatNumber(Math.Min(status.TotalDocuments, status.IndexedDocuments + status.SkippedDocuments + status.FailedDocuments + 1));
        var total = this.FormatNumber(status.TotalDocuments);
        if (isMailbox)
        {
            return status.CurrentDocumentBlock is { } mailBlock
                ? string.Format(T("Mail {0} of {1} is being indexed: block {2}."), currentNumber, total, this.FormatNumber(mailBlock))
                : string.Format(T("Mail {0} of {1} is being indexed."), currentNumber, total);
        }

        return status switch
        {
            { CurrentDocumentBlock: { } block, CurrentDocumentPage: { } page } => string.Format(T("File {0} of {1} is being indexed: block {2}, page {3}."), currentNumber, total, this.FormatNumber(block), this.FormatNumber(page)),
            { CurrentDocumentBlock: { } block } => string.Format(T("File {0} of {1} is being indexed: block {2}."), currentNumber, total, this.FormatNumber(block)),
            _ => string.Format(T("File {0} of {1} is being indexed."), currentNumber, total),
        };
    }

    private string GetSkippedText(DataSourceEmbeddingStatus status) => IsMailbox(status)
        ? string.Format(T("Skipped mails: {0}."), this.FormatNumber(status.PermanentlySkippedDocuments))
        : string.Format(TA("Skipped files: {0}. Open a group below to see why and what you can do."), this.FormatNumber(status.SkippedDocuments));

    private string GetFailedText(DataSourceEmbeddingStatus status) => IsMailbox(status)
        ? string.Format(T("Failed mails: {0}"), this.FormatNumber(status.FailedDocuments))
        : string.Format(T("Failed files: {0}"), this.FormatNumber(status.FailedDocuments));

    private string GetCurrentDocumentText(DataSourceEmbeddingStatus status) => IsMailbox(status)
        ? string.Format(T("Current mail: {0}"), status.CurrentDocument)
        : string.Format(T("Current file: {0}"), status.CurrentDocument);

    private static bool IsMailbox(DataSourceEmbeddingStatus status) => status.DataSourceType is DataSourceType.MAILBOX;

    /// <remarks>
    /// A mailbox can be searched long before it was worked through once: its first sync takes
    /// hours with a large one, newest mails first. What the index lacks until then are older mails.
    /// </remarks>
    private string GetLastSyncText(DataSourceEmbeddingStatus status) => status.LastSyncUtc is { } lastSyncUtc
        ? string.Format(T("Last complete sync: {0}"), lastSyncUtc.ToLocalTime().ToString("g", this.currentCulture))
        : T("Not synced completely yet. AI Studio works through the mailbox piece by piece, the newest mails first, and older mails are still missing.");

    /// <remarks>
    /// The data source can still be searched, which is the point of pausing its updates rather than
    /// removing it. What it misses is everything which changed since.
    /// </remarks>
    private string GetPausedText(DateTimeOffset pausedSinceUtc) => string.Format(
        T("Updates paused since {0}. The data source stays searchable, but its index lacks what changed since then."),
        pausedSinceUtc.ToLocalTime().ToString("g", this.currentCulture));

    /// <remarks>
    /// For a data source which a single Git repository holds as a whole. Nobody paused it, so there
    /// is no date: its updates go on by themselves once the indexed branch is back, or once Git is done.
    /// </remarks>
    private string GetGitPausedText(DataSourceUpdatesPause reason) => reason is DataSourceUpdatesPause.GIT_AT_WORK
        ? T("Updates paused while Git is at work in the repository of this data source, e.g., to check out another branch. AI Studio looks at the repository again once Git is done.")
        : T("Updates paused while another branch is checked out in the Git repository of this data source than the index holds. The data source stays searchable with the files of the indexed branch, and its updates go on once that branch is back.");

    /// <remarks>
    /// E.g., a SharePoint site opened in Windows Explorer, whose file system reports no changes. No
    /// setting of AI Studio can change that, so the note names the reason and what still works.
    /// </remarks>
    private bool CannotWatch(DataSourceEmbeddingStatus status) => this.DataSourceEmbeddingService.CannotWatch(status.DataSourceId);

    private string FormatNumber(int value) => value.ToString("N0", this.currentCulture);

    /// <remarks>
    /// A paused data source is gray rather than green: it is fine, but nothing keeps it up to date.
    /// </remarks>
    private static Color GetStatusColor(DataSourceEmbeddingStatus status) => status.State switch
    {
        DataSourceEmbeddingState.RUNNING => Color.Warning,
        DataSourceEmbeddingState.QUEUED => Color.Info,
        DataSourceEmbeddingState.PAUSED => Color.Default,
        _ => status.Health switch
        {
            DataSourceEmbeddingHealth.ERROR => Color.Error,
            DataSourceEmbeddingHealth.WARNING => Color.Warning,
            DataSourceEmbeddingHealth.HEALTHY => Color.Success,
            _ => Color.Default,
        },
    };

    /// <summary>
    /// What a group of failures has in common.
    /// </summary>
    /// <remarks>
    /// Also the key the failures are grouped by: two of them belong together exactly when the
    /// list would say the same thing about both.
    /// </remarks>
    private sealed record FailureCause(int Priority, string Title, string Icon, Color Color, bool IsPermanent, bool NeedsProviderSettings, bool ShowsMessagePerFile);

    private sealed record FailureGroup(FailureCause Cause, string EmbeddingProviderName, IReadOnlyList<DataSourceEmbeddingFailure> Failures);

    private sealed record IgnoredFileCause(int Priority, string Title, string Description, string Icon, Color Color, bool NeedsDataSourceSettings, bool NeedsTranscriptionSettings);

    private sealed record IgnoredFileGroup(IgnoredFileCause Cause, IReadOnlyList<DataSourceEmbeddingIgnoredFile> Files);

    /// <summary>
    /// Puts the failures of a data source into one group per cause, the most pressing one first.
    /// </summary>
    /// <remarks>
    /// Within a priority, the largest group comes first: it is the one telling the user the most
    /// about their folder.
    /// </remarks>
    private IReadOnlyList<FailureGroup> GetFailureGroups(DataSourceEmbeddingStatus status) => status.Failures
        .GroupBy(this.GetFailureCause)
        .Select(group => new FailureGroup(group.Key, GetEmbeddingProviderName(group), group.OrderBy(failure => IsMailbox(status) ? GetMailName(failure) : failure.DocumentKey, StringComparer.OrdinalIgnoreCase).ToList()))
        .OrderBy(group => group.Cause.Priority)
        .ThenByDescending(group => group.Failures.Count)
        .ThenBy(group => group.Cause.Title, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private FailureCause GetFailureCause(DataSourceEmbeddingFailure failure)
    {
        //
        // Anything the provider answered comes first: it stops the entire data source, while a
        // file nobody can read costs that one file:
        //
        if (failure.FailureReason is not ProviderRequestFailureReason.NONE)
        {
            var isFixedInSettings = failure.FailureReason.IsFixedInProviderSettings;
            return new FailureCause(isFixedInSettings ? 0 : 1, failure.FailureReason.Name, isFixedInSettings ? AppIcons.KEY : AppIcons.PROVIDER_ERROR, Color.Error, false, isFixedInSettings, true);
        }

        //
        // Codes without a name of their own carry everything they know in the message of the
        // single file, which is why those groups show that message per file:
        //
        var causeName = failure.ExtractionCode.IndexingCauseName;
        var hasCauseName = !string.IsNullOrWhiteSpace(causeName);
        var title = hasCauseName ? causeName : T("Other cause");

        var showsMessagePerFile = !hasCauseName || failure.ExtractionCode is FileExtractionErrorCode.MEDIA_PROCESSING_FAILED;
        return failure.IsPermanent
            ? new FailureCause(3, title, AppIcons.SKIPPED, Color.Default, true, false, showsMessagePerFile)
            : new FailureCause(2, title, AppIcons.WARNING, Color.Warning, false, false, !hasCauseName);
    }

    private static string GetEmbeddingProviderName(IEnumerable<DataSourceEmbeddingFailure> failures) => failures
        .Select(failure => failure.EmbeddingProviderName)
        .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? string.Empty;

    private static string GetGroupHeader(FailureGroup group) => $"{group.Cause.Title} ({group.Failures.Count})";

    private IReadOnlyList<IgnoredFileGroup> GetIgnoredFileGroups(DataSourceEmbeddingStatus status) => status.IgnoredFiles
        .GroupBy(file => this.GetIgnoredFileCause(status, file))
        .Select(group => new IgnoredFileGroup(group.Key, group.OrderBy(file => file.FilePath, StringComparer.OrdinalIgnoreCase).ToList()))
        .OrderBy(group => group.Cause.Priority)
        .ThenByDescending(group => group.Files.Count)
        .ThenBy(group => group.Cause.Title, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private IgnoredFileCause GetIgnoredFileCause(DataSourceEmbeddingStatus status, DataSourceEmbeddingIgnoredFile file) => file.Reason switch
    {
        DataSourceEmbeddingIgnoreReason.TOO_LARGE => new IgnoredFileCause(
            0,
            T("Too large"),
            string.Format(TA("These files match the data source patterns, but they are larger than its limit of {0}. You can raise the limit in the expert settings of the data source."), this.GetMaxFileSizeText(status)),
            AppIcons.FILE_SIZE,
            Color.Warning,
            true,
            false),
        DataSourceEmbeddingIgnoreReason.TRANSCRIPTION_PROVIDER_MISSING => new IgnoredFileCause(
            0,
            T("No transcription provider"),
            TA("These audio or video files match the data source patterns, but no transcription provider is configured that AI Studio may use. Once you choose one in the settings, AI Studio transcribes the files and adds their text to the index."),
            AppIcons.MICROPHONE_OFF,
            Color.Warning,
            false,
            true),
        DataSourceEmbeddingIgnoreReason.TRANSCRIPTION_PROVIDER_NOT_ALLOWED => new IgnoredFileCause(
            0,
            T("Transcription provider not allowed"),
            TA("These audio or video files match the data source patterns, but your transcription provider does not meet the confidence level this data source requires. Choose another transcription provider, or change the confidence level of the data source."),
            AppIcons.SECURITY_BLOCKED,
            Color.Warning,
            true,
            true),
        DataSourceEmbeddingIgnoreReason.IMAGE_NOT_SUPPORTED => new IgnoredFileCause(
            1,
            FileTypes.IMAGE.FilterName,
            T("These image files match the data source patterns, but images cannot currently be added to the index."),
            AppIcons.IMAGE_NOT_SUPPORTED,
            Color.Default,
            false,
            false),
        _ => throw new ArgumentOutOfRangeException(nameof(file.Reason), file.Reason, null),
    };

    /// <remarks>
    /// Read from the settings rather than carried by the status: the user who raised the limit
    /// right away reads the new one, and the next run, which the change starts, settles the list.
    /// </remarks>
    private string GetMaxFileSizeText(DataSourceEmbeddingStatus status)
    {
        var maxFileSizeMegabytes = this.SettingsManager.ConfigurationData.DataSources
            .OfType<DataSourceLocalDirectory>()
            .Where(dataSource => dataSource.Id == status.DataSourceId)
            .Select(dataSource => dataSource.EffectiveMaxFileSizeMegabytes)
            .DefaultIfEmpty(FolderFileSelection.DEFAULT_MAX_FILE_SIZE_MEGABYTES)
            .First();

        return FolderFileSelection.MegabytesToBytes(maxFileSizeMegabytes).FileSize();
    }

    private static string GetIgnoredGroupHeader(IgnoredFileGroup group) => $"{group.Cause.Title} ({group.Files.Count})";

    private string GetFilePatternExclusionGroupText(DataSourceEmbeddingFilePatternGroup group) => string.IsNullOrWhiteSpace(group.FileType)
        ? string.Format(T("Files without an extension ({0})"), this.FormatNumber(group.FileCount))
        : string.Format(T("{0} files ({1})"), group.FileType, this.FormatNumber(group.FileCount));

    /// <remarks>
    /// Written the way the exclusion list names folders, so the entry which caught a folder is easy to find.
    /// </remarks>
    private string GetExcludedFolderGroupText(DataSourceEmbeddingExcludedFolderGroup group) => $"{group.FolderName}{FileExclusions.FOLDER_SUFFIX} ({this.FormatNumber(group.FolderCount)})";

    private static string GetFileName(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        return string.IsNullOrWhiteSpace(fileName) ? filePath : fileName;
    }

    private string GetOccurrenceText(DataSourceEmbeddingFailure failure) => failure.OccurredAtUtc > DateTimeOffset.MinValue ? failure.OccurredAtUtc.ToLocalTime().ToString("g", this.currentCulture) : string.Empty;

    /// <remarks>
    /// A failure which was not about one file, such as a folder which is gone, carries the name of
    /// the data source instead of a path. There is nothing to show for those, nor for a mail, which
    /// lies on a server.
    /// </remarks>
    private static bool CanShowInFileManager(DataSourceEmbeddingStatus status, DataSourceEmbeddingFailure failure) => !IsMailbox(status) && !string.IsNullOrWhiteSpace(failure.DocumentKey) && Path.IsPathRooted(failure.DocumentKey);

    private static bool CanShowInFileManager(DataSourceEmbeddingStatus status, string filePath) => !IsMailbox(status) && !string.IsNullOrWhiteSpace(filePath) && Path.IsPathRooted(filePath);

    /// <summary>
    /// How a failed mail is called in the list: by its subject, which is all the user knows it by.
    /// </summary>
    /// <remarks>
    /// The key of a mail is a hash, which means nothing to anybody. A failure which was not about
    /// one mail carries the name of the mailbox instead.
    /// </remarks>
    private static string GetMailName(DataSourceEmbeddingFailure failure) => string.IsNullOrWhiteSpace(failure.DisplayName) ? failure.DocumentKey : failure.DisplayName;

    /// <summary>
    /// Opens the file browser of the system and selects the file in it.
    /// </summary>
    /// <remarks>
    /// Reading that a file could not be indexed is where the work starts, not where it ends: the
    /// file has to be opened, replaced, or run through an OCR. This is the same way out the log
    /// viewer offers for the log files.
    /// </remarks>
    private Task ShowInFileManager(DataSourceEmbeddingFailure failure) => this.ShowInFileManager(failure.DocumentKey);

    private async Task ShowInFileManager(string filePath)
    {
        OpenPathResponse response;
        try
        {
            response = await this.RustService.TryOpenPathInRuntimeFileManager(filePath);
        }
        catch (Exception e)
        {
            this.Logger.LogWarning(e, "Could not show a file of the embedding failure list in the file manager.");
            await this.MessageBus.SendError(new(AppIcons.FOLDER_OPEN, T("Could not open the file location.")));
            return;
        }

        if (response.Success)
            return;

        var issue = string.IsNullOrWhiteSpace(response.Issue) ? T("Unknown error") : response.Issue;
        await this.MessageBus.SendError(new(AppIcons.FOLDER_OPEN, string.Format(T("Could not open the file location: {0}"), issue)));
    }

    /// <remarks>
    /// Offered whenever a run may start, not only after a failure: a folder whose file system reports
    /// no changes, and every data source while the automatic refresh is off, notice changes only
    /// through it. A run reads no unchanged file again, so offering it costs little.
    ///
    /// An unreadable index is left to the repair button below: another attempt would open the same
    /// store and fail the same way, so offering both would be offering one that does nothing.
    /// </remarks>
    private bool CanRefresh(DataSourceEmbeddingStatus status)
    {
        return this.DataSourceEmbeddingService.CanRefreshDataSource(status.DataSourceId) &&
               status is { VectorStoreUnreadable: false, State: not DataSourceEmbeddingState.RUNNING and not DataSourceEmbeddingState.QUEUED and not DataSourceEmbeddingState.PAUSED };
    }

    /// <remarks>
    /// Offered for the one failure which no further attempt gets past. It is a button of its own
    /// and not the refresh one, because what it does is not what the user expects of a refresh:
    /// everything indexed so far is thrown away and paid for again.
    /// </remarks>
    private bool CanRepair(DataSourceEmbeddingStatus status)
    {
        return this.DataSourceEmbeddingService.CanRefreshDataSource(status.DataSourceId) &&
            status is { State: DataSourceEmbeddingState.FAILED, VectorStoreUnreadable: true };
    }

    /// <summary>
    /// Takes the user to the settings, where embedding and transcription providers are configured.
    /// </summary>
    /// <remarks>
    /// Offered only for a problem a provider setting fixes. Reading what went wrong and then
    /// having to find the right page is where people give up.
    /// </remarks>
    private void OpenProviderSettings() => this.NavigationManager.NavigateTo(Routes.SETTINGS);

    /// <summary>
    /// Whether the user may pause or resume the updates of a data source, and whether they are paused now.
    /// </summary>
    /// <remarks>
    /// Read from the settings, not from the status: the status follows only once the service got
    /// around to it, and the button has to offer the opposite of what the user chose last.
    /// </remarks>
    private bool TryGetPausable(DataSourceEmbeddingStatus status, out bool areUpdatesPaused)
    {
        areUpdatesPaused = false;
        if (!DataSourceEditing.TryGetPausable(this.SettingsManager, status.DataSourceId, out var dataSource))
            return false;

        areUpdatesPaused = dataSource.AreUpdatesPaused;
        return true;
    }

    /// <remarks>
    /// The page reloads through CONFIGURATION_CHANGED, which it receives like everybody else.
    /// </remarks>
    private async Task SetUpdatesPaused(DataSourceEmbeddingStatus status, bool paused)
    {
        if (await DataSourceEditing.SetUpdatesPausedAsync(this.SettingsManager, this.DataSourceEmbeddingService, status.DataSourceId, paused))
            await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    private async Task RefreshDataSource(DataSourceEmbeddingStatus status)
    {
        await this.DataSourceEmbeddingService.RetryDataSourceAsync(status.DataSourceId);
        this.ReloadStatuses();
        await this.InvokeAsync(this.StateHasChanged);
    }

    /// <summary>
    /// Opens the settings of a mailbox, e.g. to enter the current password after a refused sign-in.
    /// </summary>
    /// <remarks>
    /// Saving them syncs the mailbox right away. With a new password, that sync is allowed to sign
    /// in. The page reloads through CONFIGURATION_CHANGED, which it receives like everybody else.
    /// </remarks>
    private async Task ChangeMailboxSettings(DataSourceEmbeddingStatus status)
    {
        if (await MailboxEditing.EditAsync(this.DialogService, this.SettingsManager, this.DataSourceEmbeddingService, status.DataSourceId))
            await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    /// <remarks>
    /// Not offered for a data source the organization manages: its settings cannot be edited.
    /// </remarks>
    private bool CanEditDataSource(DataSourceEmbeddingStatus status) => DataSourceEditing.CanEdit(this.SettingsManager, status.DataSourceId);

    /// <summary>
    /// Opens the settings of a data source, e.g. to select the new location of a moved folder.
    /// </summary>
    /// <remarks>
    /// Saving them indexes the data source right away, and that run reconnects what is already
    /// stored to the new location. The page reloads through CONFIGURATION_CHANGED, which it
    /// receives like everybody else.
    /// </remarks>
    private async Task EditDataSource(DataSourceEmbeddingStatus status)
    {
        if (await DataSourceEditing.EditAsync(this.DialogService, this.SettingsManager, this.DataSourceEmbeddingService, status.DataSourceId))
            await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    /// <summary>
    /// Names the number of documents on the button which removes them, since the agreement holds for exactly that number.
    /// </summary>
    private string GetRemovalButtonText(DataSourceEmbeddingStatus status, int removalCount) => string.Format(
        IsMailbox(status) ? T("Remove {0} mails from the index") : T("Remove {0} files from the index"),
        removalCount.CompactCount());

    /// <summary>
    /// Agrees to the removal a data source held back, for the very number the user read.
    /// </summary>
    private async Task ApproveRemoval(DataSourceEmbeddingStatus status)
    {
        if (status.PendingRemovalCount is not { } removalCount)
            return;

        if (!await this.DataSourceEmbeddingService.ApprovePendingRemovalAsync(status.DataSourceId, removalCount))
            await this.MessageBus.SendWarning(new(AppIcons.REMOVE_FROM_INDEX, TA("Your agreement could not be recorded: either the number of documents to remove changed in the meantime, or the index cannot be reached. AI Studio asks you again during the next update of this data source.")));

        this.ReloadStatuses();
        await this.InvokeAsync(this.StateHasChanged);
    }

    /// <remarks>
    /// The choice of a Git branch queues a run of the data source, which shows once the statuses are read again.
    /// </remarks>
    private async Task ReloadAfterBranchChosen()
    {
        this.ReloadStatuses();
        await this.InvokeAsync(this.StateHasChanged);
    }

    private async Task RepairDataSource(DataSourceEmbeddingStatus status)
    {
        if (!await DataSourceRepair.ConfirmAndRepairAsync(this.DialogService, this.DataSourceEmbeddingService, status.DataSourceId, status.DataSourceName))
            return;

        this.ReloadStatuses();
        await this.InvokeAsync(this.StateHasChanged);
    }
}
