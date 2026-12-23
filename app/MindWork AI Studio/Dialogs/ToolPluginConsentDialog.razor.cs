using AIStudio.Components;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Shows what a tool plugin does, and lets the user consent to it or switch it on.
/// </summary>
/// <remarks>
/// There is one dialog for all plugins, whoever vouches for them: one which needs a consent, one which
/// changed since the user consented, one of the organization, and one which is blocked. Open it through
/// ShowAsync, which never opens it while the preview of tool plugins is switched off.<br/><br/>
/// The dialog keeps showing the version it was opened with. When that version does not run anymore, it
/// says so and takes no consent.
/// </remarks>
public partial class ToolPluginConsentDialog : MSGComponentBase
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginConsentDialog).Namespace, nameof(ToolPluginConsentDialog));

    private new static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolPluginConsentDialog).Namespace, nameof(ToolPluginConsentDialog));

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    /// <summary>
    /// What there is to see about the plugin.
    /// </summary>
    [Parameter]
    public ToolPluginReview Review { get; set; } = null!;

    [Inject]
    private ToolPluginTrustService TrustService { get; init; } = null!;

    private ToolPluginReview review = null!;
    private bool isEnabling;
    private bool hasFailed;

    /// <summary>
    /// Shows a plugin to the user.
    /// </summary>
    /// <param name="dialogService">The dialog service of the caller.</param>
    /// <param name="trustService">Knows which plugins run and whether they may be used.</param>
    /// <param name="textFilter">Knows the texts of the plugins as the model reads them.</param>
    /// <param name="pluginId">The ID of the plugin.</param>
    /// <returns>True when the user switched the plugin on.</returns>
    public static async Task<bool> ShowAsync(IDialogService dialogService, ToolPluginTrustService trustService, ToolPluginTextFilter textFilter, Guid pluginId)
    {
        if (!trustService.IsPreviewEnabled)
            return false;

        if (ToolPluginReview.Of(pluginId, trustService, textFilter) is not { } review)
        {
            await dialogService.ShowMessageBoxAsync(TB("Tool plugin"), TA("AI Studio is still checking this plugin. Please try again in a moment."), TB("Close"));
            return false;
        }

        var dialogParameters = new DialogParameters<ToolPluginConsentDialog>
        {
            { x => x.Review, review },
        };

        var dialogReference = await dialogService.ShowAsync<ToolPluginConsentDialog>(string.Format(TB("Tool plugin: {0}"), review.Plugin.Name), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false, Data: true };
    }

    #region Overrides of MSGComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.review = this.Review;
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        await base.OnInitializedAsync();
    }

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            case Event.PLUGINS_RELOADED:
            case Event.CONFIGURATION_CHANGED:
                this.review = this.review.Update(this.TrustService);
                await this.InvokeAsync(this.StateHasChanged);
                break;
        }
    }

    #endregion

    private void Close() => this.MudDialog.Cancel();

    private async Task EnableAsync()
    {
        if (this.isEnabling)
            return;

        this.isEnabling = true;
        this.hasFailed = false;
        try
        {
            if (await this.TrustService.EnableAfterReviewAsync(this.review.Plugin.Id, this.review.Plugin.Snapshot.Hash))
            {
                this.MudDialog.Close(DialogResult.Ok(true));
                return;
            }

            this.review = this.review.Update(this.TrustService);
            this.hasFailed = true;
        }
        finally
        {
            this.isEnabling = false;
        }
    }
}