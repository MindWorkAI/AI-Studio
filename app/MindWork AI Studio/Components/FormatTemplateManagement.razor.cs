using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

/// <summary>
/// Manages the stored format templates. Used by the format template settings dialog, which the
/// export menu of an answer opens, and by the format template panel in the app settings. Adding
/// and importing a format template is up to FormatTemplateAddButtons, which each of them places on
/// its own.
/// </summary>
public partial class FormatTemplateManagement : MSGComponentBase
{
    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    /// <summary>
    /// The IDs of the format templates whose file cannot be found.
    /// </summary>
    private IReadOnlySet<string> templateIdsWithMissingFile = new HashSet<string>();

    /// <summary>
    /// The files the latest lookup looks for, so that a change of something else does not start another one.
    /// </summary>
    private IReadOnlyList<TemplateFile> lookedUpFiles = [];

    /// <summary>
    /// Ends the latest lookup unheard, once a newer one or the end of the component replaces it.
    /// </summary>
    private CancellationTokenSource? lookupCancellation;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        await this.FindMissingFilesAsync();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            case Event.CONFIGURATION_CHANGED:
                await this.FindMissingFilesAsync();
                this.StateHasChanged();
                break;
        }
    }

    protected override void DisposeResources()
    {
        this.lookupCancellation?.Cancel();
        this.lookupCancellation?.Dispose();
        base.DisposeResources();
    }

    #endregion

    /// <summary>
    /// Looks up which template files cannot be found.
    /// </summary>
    /// <remarks>
    /// Done once after each change of the templates or their files rather than with each render, and on a background
    /// thread: a template on a network share which is not connected can take a while to answer. Changes may come
    /// faster than that, so only the latest lookup counts; an earlier one, which may finish later, ends unheard.
    /// </remarks>
    private async Task FindMissingFilesAsync()
    {
        var files = this.SettingsManager.ConfigurationData.FormatTemplates.Select(formatTemplate => new TemplateFile(formatTemplate.Id, formatTemplate.FilePath)).ToList();
        if (files.SequenceEqual(this.lookedUpFiles))
            return;

        this.lookedUpFiles = files;
        this.lookupCancellation?.Cancel();
        this.lookupCancellation?.Dispose();
        this.lookupCancellation = new CancellationTokenSource();

        // Taken before the lookup, since a newer one or the end of the component disposes the source meanwhile:
        var token = this.lookupCancellation.Token;
        var missingFileIds = await Task.Run(() => files.Where(file => !File.Exists(file.FilePath)).Select(file => file.Id).ToHashSet());
        if (!token.IsCancellationRequested)
            this.templateIdsWithMissingFile = missingFileIds;
    }

    private async Task EditFormatTemplate(FormatTemplate formatTemplate)
    {
        if (formatTemplate.IsEnterpriseConfiguration)
            return;

        var dialogReference = await this.DialogService.ShowAsync<FormatTemplateDialog>(T("Edit Format Template"), FormatTemplateDialog.ParametersOf(formatTemplate, isEditing: true), DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        var editedFormatTemplate = (FormatTemplate)dialogResult.Data!;
        this.SettingsManager.ConfigurationData.FormatTemplates[this.SettingsManager.ConfigurationData.FormatTemplates.IndexOf(formatTemplate)] = editedFormatTemplate;

        await this.SettingsManager.StoreSettings();
        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    private async Task ViewFormatTemplate(FormatTemplate formatTemplate)
    {
        await this.DialogService.ShowAsync<FormatTemplateDialog>(T("View Format Template"), FormatTemplateDialog.ParametersOf(formatTemplate, isEditing: true, isReadOnly: true), DialogOptions.FULLSCREEN);
    }

    private async Task ExportFormatTemplate(FormatTemplate formatTemplate)
    {
        if (!this.SettingsManager.ConfigurationData.App.ShowAdminSettings)
            return;

        if (formatTemplate.IsEnterpriseConfiguration)
            return;

        var luaCode = formatTemplate.ExportAsConfigurationSection();
        if (!string.IsNullOrWhiteSpace(luaCode))
            await this.RustService.CopyText2Clipboard(luaCode);
    }

    private async Task DeleteFormatTemplate(FormatTemplate formatTemplate)
    {
        if (formatTemplate.IsEnterpriseConfiguration)
            return;

        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Message, string.Format(TA("Are you sure you want to delete the format template '{0}'?"), formatTemplate.Name) },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Delete Format Template"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        this.SettingsManager.ConfigurationData.FormatTemplates.Remove(formatTemplate);
        await this.SettingsManager.StoreSettings();

        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    /// <summary>
    /// The file of a format template, as a lookup looks for it.
    /// </summary>
    /// <param name="Id">The ID of the format template.</param>
    /// <param name="FilePath">The path of its file.</param>
    private sealed record TemplateFile(string Id, string FilePath);
}