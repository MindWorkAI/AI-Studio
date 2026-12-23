using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Keeps everything which follows from the running tool plugins up to date, in the right order.
/// </summary>
/// <remarks>
/// When the plugins or the settings change, three things follow from it, and each needs the one before:
/// whether a plugin is trusted, the filtered texts of the plugins, and the tools in the registry.<br/><br/>
/// Tool plugins load whether their preview is on or not, so that switching it on needs no restart. But
/// without the preview, nothing is filtered, and the organization enables nothing. Both are made up for
/// as soon as somebody switches the preview on.<br/><br/>
/// Every step runs under one semaphore, since the plugin factory and the message bus call in from other
/// threads. The synchronous steps wait for it without await: their callers in PluginFactory are
/// synchronous, and nothing under the semaphore waits for them.
/// </remarks>
public sealed class ToolPluginCoordinator : IMessageBusReceiver
{
    private readonly SemaphoreSlim updateSemaphore = new(1, 1);
    private readonly SettingsManager settingsManager;
    private readonly ToolPluginTrustService trustService;
    private readonly ToolPluginTextFilter textFilter;
    private readonly ToolRegistry toolRegistry;
    private readonly MessageBus messageBus;

    /// <summary>
    /// Whether the plugins loaded while the preview was off, so that the activations of the organization were not applied yet.
    /// </summary>
    private volatile bool areActivationsPending;

    /// <param name="appTools">The tools of AI Studio, whose settings owners no plugin may take as its namespace.</param>
    public ToolPluginCoordinator(SettingsManager settingsManager, ToolPluginTrustService trustService, ToolPluginTextFilter textFilter, ToolRegistry toolRegistry, MessageBus messageBus, IEnumerable<IToolImplementation> appTools)
    {
        this.settingsManager = settingsManager;
        this.trustService = trustService;
        this.textFilter = textFilter;
        this.toolRegistry = toolRegistry;
        this.messageBus = messageBus;

        // Never the tools of plugins: Program.cs registers only the tools of the app as IToolImplementation.
        this.trustService.ReserveNamespacesOfApp(appTools.Select(tool => ToolSettingsService.GetSettingsOwnerId(tool.GetDefinition())));
        this.messageBus.RegisterComponent(this);
        this.messageBus.ApplyFilters(this, [], [Event.CONFIGURATION_CHANGED]);
    }

    /// <summary>
    /// Takes over the tool plugins after the plugins started, before anybody hears about it.
    /// </summary>
    /// <param name="candidates">All running tool plugins.</param>
    public async Task PluginsStartedAsync(IReadOnlyList<ToolPluginCandidate> candidates)
    {
        await this.updateSemaphore.WaitAsync();
        try
        {
            this.trustService.SetPlugins(candidates);
            if (this.trustService.IsPreviewEnabled)
                await this.textFilter.FilterAsync(candidates.Select(candidate => candidate.Plugin).ToList());

            this.toolRegistry.Rebuild();
        }
        finally
        {
            this.updateSemaphore.Release();
        }
    }

    /// <summary>
    /// Takes over the tool plugins which are left after some were unloaded.
    /// </summary>
    /// <param name="candidates">All tool plugins which are still running.</param>
    public void PluginsRemoved(IReadOnlyList<ToolPluginCandidate> candidates)
    {
        this.updateSemaphore.Wait();
        try
        {
            this.trustService.SetPlugins(candidates);
            this.toolRegistry.Rebuild();
        }
        finally
        {
            this.updateSemaphore.Release();
        }
    }

    /// <summary>
    /// Applies what the organization decided, once all of its configuration plugins had their say.
    /// </summary>
    /// <remarks>
    /// The approvals are complete only then: a withdrawn one still counts while the plugins start.
    /// </remarks>
    /// <returns>True when the settings were changed and have to be stored, otherwise false.</returns>
    public bool OrganizationRulesSettled()
    {
        this.updateSemaphore.Wait();
        try
        {
            var wereSettingsChanged = false;
            if (this.trustService.IsPreviewEnabled)
            {
                this.areActivationsPending = false;
                wereSettingsChanged = PluginFactory.RefreshToolPluginActivations(this.trustService.Candidates);
            }
            else
                this.areActivationsPending = true;

            this.trustService.Refresh();
            return wereSettingsChanged;
        }
        finally
        {
            this.updateSemaphore.Release();
        }
    }

    #region IMessageBusReceiver

    public async Task ProcessMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data)
    {
        if (triggeredEvent is Event.CONFIGURATION_CHANGED)
            await this.FollowSettingsAsync();
    }

    public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data) => Task.FromResult(MessageBusAnswer<TResult>.NONE);

    #endregion

    /// <summary>
    /// Catches up after the settings changed, e.g., because somebody switched the preview on.
    /// </summary>
    /// <remarks>
    /// Every change of any setting ends up here, and most of them change nothing for tool plugins. Only
    /// when something did change, everybody hears about the settings once more. That message comes back
    /// here as well, finds nothing left to do, and ends it.<br/><br/>
    /// It also checks the texts of a plugin again for which the filter could not run before, since such
    /// a plugin is not offered. A check which fails once more counts as no change, see ToolPluginTextFilter.
    /// </remarks>
    internal async Task FollowSettingsAsync()
    {
        if (this.trustService.Candidates.Count is 0)
            return;

        bool hasChanged;
        await this.updateSemaphore.WaitAsync();
        try
        {
            hasChanged = this.trustService.Refresh();
            if (this.trustService.IsPreviewEnabled)
            {
                if (this.areActivationsPending)
                {
                    this.areActivationsPending = false;
                    hasChanged = true;
                    if (PluginFactory.RefreshToolPluginActivations(this.trustService.Candidates))
                        await this.settingsManager.StoreSettings();
                }

                if (await this.textFilter.FilterAsync(this.trustService.Candidates.Select(candidate => candidate.Plugin).ToList()))
                {
                    this.toolRegistry.Rebuild();
                    hasChanged = true;
                }
            }
        }
        finally
        {
            this.updateSemaphore.Release();
        }

        if (hasChanged)
            await this.messageBus.SendMessage<bool>(null, Event.CONFIGURATION_CHANGED);
    }
}