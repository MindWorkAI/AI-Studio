using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

/// <summary>
/// Manages the stored document templates. Used by the document template settings dialog, which the
/// export menu of an answer opens, and by the document template panel in the app settings. Adding
/// and importing a document template is up to DocumentTemplateAddButtons, which each of them places on
/// its own.
/// </summary>
public partial class DocumentTemplateManagement : MSGComponentBase
{
    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private DocumentTemplateStructureService StructureService { get; init; } = null!;

    /// <summary>
    /// The IDs of the document templates whose file cannot be found.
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

    /// <summary>
    /// Whether the help shows the placeholders which document templates take.
    /// </summary>
    private bool showPlaceholderHelp;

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
        var files = this.SettingsManager.ConfigurationData.DocumentTemplates.Select(documentTemplate => new TemplateFile(documentTemplate.Id, documentTemplate.FilePath)).ToList();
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

    private void TogglePlaceholderHelp() => this.showPlaceholderHelp = !this.showPlaceholderHelp;

    private async Task EditDocumentTemplate(DocumentTemplate documentTemplate)
    {
        if (documentTemplate.IsEnterpriseConfiguration)
            return;

        var dialogReference = await this.DialogService.ShowAsync<DocumentTemplateDialog>(T("Edit Document Template"), DocumentTemplateDialog.ParametersOf(documentTemplate, isEditing: true), DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        var editedDocumentTemplate = (DocumentTemplate)dialogResult.Data!;
        this.SettingsManager.ConfigurationData.DocumentTemplates[this.SettingsManager.ConfigurationData.DocumentTemplates.IndexOf(documentTemplate)] = editedDocumentTemplate;

        await this.SettingsManager.StoreSettings();
        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    private async Task ViewDocumentTemplate(DocumentTemplate documentTemplate)
    {
        await this.DialogService.ShowAsync<DocumentTemplateDialog>(T("View Document Template"), DocumentTemplateDialog.ParametersOf(documentTemplate, isEditing: true, isReadOnly: true), DialogOptions.FULLSCREEN);
    }

    /// <summary>
    /// Shows which placeholders of AI Studio a template holds, and which of them AI Studio cannot fill.
    /// </summary>
    private async Task CheckPlaceholders(DocumentTemplate documentTemplate)
    {
        var parameters = new DialogParameters<DocumentTemplatePlaceholdersDialog> { { x => x.DocumentTemplate, documentTemplate } };
        await this.DialogService.ShowAsync<DocumentTemplatePlaceholdersDialog>(string.Format(T("Placeholders of the Document Template '{0}'"), documentTemplate.Name), parameters, DialogOptions.FULLSCREEN);
    }

    private async Task ExportDocumentTemplate(DocumentTemplate documentTemplate)
    {
        if (!this.SettingsManager.ConfigurationData.App.ShowAdminSettings)
            return;

        if (documentTemplate.IsEnterpriseConfiguration)
            return;

        var luaCode = documentTemplate.ExportAsConfigurationSection();
        if (!string.IsNullOrWhiteSpace(luaCode))
            await this.RustService.CopyText2Clipboard(luaCode);
    }

    /// <summary>
    /// Whether an export fills the template, so that a model analyzes it.
    /// </summary>
    private static bool IsAnalyzed(DocumentTemplate documentTemplate) => documentTemplate.Serves(FileTypes.MS_WORD_TEMPLATE);

    /// <summary>
    /// Forgets what a model found out about a Word template, e.g., after a model with a better analysis became available.
    /// </summary>
    private async Task AnalyzeAgain(DocumentTemplate documentTemplate)
    {
        var isForgotten = await this.StructureService.ForgetAsync(documentTemplate.FilePath, CancellationToken.None);
        var message = isForgotten
            ? string.Format(T("AI Studio analyzes the template '{0}' again at the next export into it."), documentTemplate.Name)
            : string.Format(T("AI Studio holds no analysis of the template '{0}'."), documentTemplate.Name);

        await this.MessageBus.SendInfo(new(AppIcons.DOCUMENT_STRUCTURE_ANALYSIS, message));
    }

    private async Task DeleteDocumentTemplate(DocumentTemplate documentTemplate)
    {
        if (documentTemplate.IsEnterpriseConfiguration)
            return;

        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Message, string.Format(TA("Are you sure you want to delete the document template '{0}'?"), documentTemplate.Name) },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Delete Document Template"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        this.SettingsManager.ConfigurationData.DocumentTemplates.Remove(documentTemplate);
        await this.SettingsManager.StoreSettings();
        await this.StructureService.ForgetDeletedAsync(documentTemplate, this.SettingsManager.ConfigurationData.DocumentTemplates, CancellationToken.None);

        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    /// <summary>
    /// The file of a document template, as a lookup looks for it.
    /// </summary>
    /// <param name="Id">The ID of the document template.</param>
    /// <param name="FilePath">The path of its file.</param>
    private sealed record TemplateFile(string Id, string FilePath);
}