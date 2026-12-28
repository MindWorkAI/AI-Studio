using System.Reflection;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Metadata;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Tools.Services;

public sealed class UpdateService : BackgroundService, IMessageBusReceiver
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(UpdateService).Namespace, nameof(UpdateService));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(UpdateService).Namespace, nameof(UpdateService));
    
    private static bool IS_INITIALIZED;

    private readonly SettingsManager settingsManager;
    private readonly MessageBus messageBus;
    private readonly RustService rust;
    private readonly UpdatePolicy updatePolicy;
    private readonly NewestInstalledVersion newestInstalledVersion;
    private readonly ILogger<UpdateService> logger;

    /// <summary>
    /// Completes once the settings hold what the configuration of an organization says about updates.
    /// </summary>
    private readonly TaskCompletionSource configurationReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    
    public UpdateService(MessageBus messageBus, SettingsManager settingsManager, RustService rust, UpdatePolicy updatePolicy, NewestInstalledVersion newestInstalledVersion, ILogger<UpdateService> logger)
    {
        this.settingsManager = settingsManager;
        this.messageBus = messageBus;
        this.rust = rust;
        this.updatePolicy = updatePolicy;
        this.newestInstalledVersion = newestInstalledVersion;
        this.logger = logger;

        this.messageBus.RegisterComponent(this);
        this.ApplyFilters([], [ Event.USER_SEARCH_FOR_UPDATE ]);
    }
    
    #region Overrides of BackgroundService

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        //
        // Wait until the app is fully initialized.
        //
        while (!stoppingToken.IsCancellationRequested && !IS_INITIALIZED)
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);

        await this.newestInstalledVersion.RememberStartAsync(Assembly.GetExecutingAssembly().GetCustomAttribute<MetaDataAttribute>()?.Version ?? string.Empty);

        //
        // Until the plugins were loaded, the settings hold what the configuration of an organization
        // said last time. It may have turned off updates meanwhile, because of a faulty version:
        //
        if (!await PluginFactory.WaitForFirstLoadAsync(stoppingToken))
            this.logger.LogWarning("The plugins were not loaded within {TimeoutSeconds:F0} seconds. AI Studio searches for updates with the settings as they are, without what the configuration of an organization may change later.", PluginFactory.FIRST_LOAD_WAIT_LIMIT.TotalSeconds);

        this.configurationReady.TrySetResult();

        DateTimeOffset? lastAutomaticCheck = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            var interval = this.GetCurrentUpdateInterval();
            if (this.updatePolicy.AllowsAutomaticChecks &&
                (
                    lastAutomaticCheck is null ||
                    interval != Timeout.InfiniteTimeSpan && DateTimeOffset.UtcNow - lastAutomaticCheck >= interval)
                )
            {
                await this.CheckForUpdate();
                lastAutomaticCheck = DateTimeOffset.UtcNow;
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
    
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        this.messageBus.Unregister(this);
        await base.StopAsync(cancellationToken);
    }

    #endregion

    #region Implementation of IMessageBusReceiver

    public string ComponentName => nameof(UpdateService);

    public async Task ProcessMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data)
    {
        switch (triggeredEvent)
        {
            case Event.USER_SEARCH_FOR_UPDATE:
                await this.configurationReady.Task;
                if (this.updatePolicy.AllowsManualChecks)
                    await this.CheckForUpdate(notifyUserWhenNoUpdate: true);
                break;
        }
    }
    
    public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data)
    {
        return Task.FromResult(MessageBusAnswer<TResult>.NONE);
    }

    #endregion

    private async Task CheckForUpdate(bool notifyUserWhenNoUpdate = false)
    {
        if(!IS_INITIALIZED)
            return;
        
        var response = await this.rust.CheckForUpdate();
        if (response.Error)
        {
            this.logger.LogWarning("Update check failed. The updater did not return a usable result.");

            if (notifyUserWhenNoUpdate)
            {
                await this.messageBus.SendError(new(AppIcons.ERROR, TA("Failed to check for updates. Please try again later.")));
            }

            return;
        }

        if (response.UpdateIsAvailable)
        {
            // ReSharper disable RedundantAssignment
            var isDevEnvironment = false;
            #if DEBUG
            isDevEnvironment = true;
            #endif
            // ReSharper restore RedundantAssignment
            
            var isHeldBack = await this.updatePolicy.HoldsBackAutomaticInstallationAsync(response.NewVersion);
            if (isHeldBack)
                this.logger.LogInformation("AI Studio only offers the update to version {NewVersion}, because this version was already installed on this computer.", response.NewVersion);

            if (!isDevEnvironment && !isHeldBack && this.settingsManager.ConfigurationData.App.UpdateInstallation is UpdateInstallation.AUTOMATIC)
            {
                if (!this.updatePolicy.AllowsInstallations)
                    return;

                // The main layout installs the update, since it hides the app meanwhile and reports a failure:
                await this.messageBus.SendMessage(null, Event.INSTALL_UPDATE, response);
            }
            else
                await this.messageBus.SendMessage(null, Event.UPDATE_AVAILABLE, response);
        }
        else
        {
            if (notifyUserWhenNoUpdate)
            {
                await this.messageBus.SendInfo(new(AppIcons.APP_UPDATE, TB("No update found.")));
            }
        }
    }

    private TimeSpan GetCurrentUpdateInterval() => this.settingsManager.ConfigurationData.App.UpdateInterval switch
    {
        UpdateInterval.ONCE_STARTUP => Timeout.InfiniteTimeSpan,
        UpdateInterval.HOURLY => TimeSpan.FromHours(1),
        UpdateInterval.DAILY => TimeSpan.FromDays(1),
        UpdateInterval.WEEKLY => TimeSpan.FromDays(7),
        
        _ => Timeout.InfiniteTimeSpan
    };
    
    /// <summary>
    /// Signals that the Blazor UI is ready, so queued update notifications can be shown.
    /// </summary>
    public static void MarkBlazorReady() => IS_INITIALIZED = true;
}