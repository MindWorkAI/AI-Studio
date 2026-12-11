using AIStudio.Models.Live;
using AIStudio.Settings;

namespace AIStudio.Tools.Services;

/// <summary>
/// Keeps the context windows the providers state in their model lists between two runs of the app.
/// </summary>
/// <remarks>
/// Without it, AI Studio would know the window of a model only once that model's provider loaded its
/// list in the current run, i.e., after the first chat round. The service takes the windows kept from
/// earlier runs into ListedModels once the settings have loaded, and writes them again a little
/// while after a provider stated something new. A fresh statement always replaces a kept one, see
/// ListedModels.Restore; the model list loads before every chat round anyway. Where nothing is known
/// yet, the service loads model lists in the background, see the other part of this class.
/// </remarks>
public sealed partial class ModelListingService : BackgroundService
{
    private readonly ILogger<ModelListingService> logger;
    private readonly SettingsManager settingsManager;

    public ModelListingService(ILogger<ModelListingService> logger, SettingsManager settingsManager)
    {
        this.logger = logger;
        this.settingsManager = settingsManager;

        MessageBus.INSTANCE.RegisterComponent(this);
        this.ApplyFilters([], [Event.STARTUP_COMPLETED, Event.CONFIGURATION_CHANGED]);
    }

    /// <summary>
    /// How long the service waits after a change before it writes, so that several providers
    /// reporting one after the other end up in one write.
    /// </summary>
    private static readonly TimeSpan SAVE_DELAY = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How often the service looks whether the settings have loaded.
    /// </summary>
    private static readonly TimeSpan SETTINGS_LOAD_CHECK_INTERVAL = TimeSpan.FromMilliseconds(250);

    private readonly SemaphoreSlim changed = new(0, 1);
    private volatile bool hasUnsavedChanges;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while ((!this.settingsManager.HasCompletedInitialSettingsLoad || string.IsNullOrWhiteSpace(SettingsManager.DataDirectory)) && !stoppingToken.IsCancellationRequested)
                await Task.Delay(SETTINGS_LOAD_CHECK_INTERVAL, stoppingToken);

            //
            // Listen before restoring: a provider may report while the file is read, e.g., one
            // somebody selected right after the start, and that report has to be written as well.
            // Restoring raises nothing, so it wakes no write of its own.
            //
            ListedModels.Shared.Changed += this.OnListingsChanged;

            var stored = await ModelListingsStore.TryLoadAsync(SettingsManager.DataDirectory!, this.logger, stoppingToken);
            if (stored is not null)
                ListedModels.Shared.Restore(stored, this.IsConfigured);

            while (!stoppingToken.IsCancellationRequested)
            {
                await this.changed.WaitAsync(stoppingToken);
                await Task.Delay(SAVE_DELAY, stoppingToken);

                //
                // One write which fails must not end the writing for the rest of the run, e.g.,
                // when somebody changes the providers just while the snapshot is taken. The
                // windows are still in memory, and the next change writes them again:
                //
                try
                {
                    await this.SaveAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    this.hasUnsavedChanges = true;
                    this.logger.LogWarning(exception, "The context windows of the providers cannot be stored this time. They are stored again with the next change.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The app is shutting down; StopAsync writes what is still unsaved.
        }
        catch (Exception exception)
        {
            this.logger.LogWarning(exception, "The context windows of the providers are no longer kept between runs until the app starts again.");
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        ListedModels.Shared.Changed -= this.OnListingsChanged;
        MessageBus.INSTANCE.Unregister(this);
        await this.stopping.CancelAsync();
        await base.StopAsync(cancellationToken);

        if (!this.hasUnsavedChanges)
            return;

        try
        {
            await this.SaveAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            this.logger.LogWarning(exception, "The context windows of the providers cannot be stored before the app stops.");
        }
    }

    public override void Dispose()
    {
        // A report after this point must not reach the disposed semaphore:
        ListedModels.Shared.Changed -= this.OnListingsChanged;
        base.Dispose();
        this.changed.Dispose();
        this.stopping.Dispose();
    }

    /// <summary>
    /// Wakes the loop which writes the windows. Runs on whatever thread reported, so it only signals.
    /// </summary>
    private void OnListingsChanged()
    {
        this.hasUnsavedChanges = true;
        if (this.changed.CurrentCount is 0)
        {
            try
            {
                this.changed.Release();
            }
            catch (SemaphoreFullException)
            {
                // Another report woke the loop already.
            }
        }
    }

    private async Task SaveAsync(CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(SettingsManager.DataDirectory))
            return;

        this.hasUnsavedChanges = false;
        await ModelListingsStore.SaveAsync(SettingsManager.DataDirectory, ListedModels.Shared.Snapshot(this.IsConfigured), this.logger, token);
    }

    /// <summary>
    /// Whether an ID names a provider instance which is still configured, for chats, embeddings, or transcriptions.
    /// </summary>
    private bool IsConfigured(string configuredProviderId)
    {
        var data = this.settingsManager.ConfigurationData;
        return data.Providers.Any(provider => string.Equals(provider.Id, configuredProviderId, StringComparison.OrdinalIgnoreCase))
               || data.EmbeddingProviders.Any(provider => string.Equals(provider.Id, configuredProviderId, StringComparison.OrdinalIgnoreCase))
               || data.TranscriptionProviders.Any(provider => string.Equals(provider.Id, configuredProviderId, StringComparison.OrdinalIgnoreCase));
    }
}