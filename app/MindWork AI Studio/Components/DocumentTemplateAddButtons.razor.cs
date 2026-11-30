using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

/// <summary>
/// Adds and imports document templates. It is kept apart from DocumentTemplateManagement, so that the
/// document template settings dialog can place these buttons in its footer, where they stay in reach
/// however long the table of document templates grows. The document template panel in the app settings
/// places them below the table.
/// </summary>
public partial class DocumentTemplateAddButtons : MSGComponentBase
{
    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            // The rules of the organization decide whether the import is offered:
            case Event.CONFIGURATION_CHANGED:
                this.StateHasChanged();
                break;
        }

        return Task.CompletedTask;
    }

    #endregion

    private async Task AddDocumentTemplate()
    {
        var dialogParameters = new DialogParameters<DocumentTemplateDialog>
        {
            { x => x.IsEditing, false },
        };

        await this.AddDocumentTemplate(dialogParameters, isImport: false);
    }

    private async Task ImportDocumentTemplate()
    {
        var import = await ConfigurationSnippetImportDialog.ShowAsync(this.DialogService, PluginConfigurationObjectType.DOCUMENT_TEMPLATE, T("Import Document Template"));
        if (import?.ConfigurationObject is not DocumentTemplate documentTemplate)
            return;

        await this.AddDocumentTemplate(DocumentTemplateDialog.ParametersOf(documentTemplate, isEditing: false), isImport: true);
    }

    private async Task AddDocumentTemplate(DialogParameters<DocumentTemplateDialog> dialogParameters, bool isImport)
    {
        var dialogReference = await this.DialogService.ShowAsync<DocumentTemplateDialog>(T("Add Document Template"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        //
        // An organization can lock the import while the user is still filling in the form, e.g.,
        // with a new version of its configuration plugin. Hence, the permission is checked once
        // more before the imported document template is stored:
        //
        if (isImport && !this.SettingsManager.ConfigurationData.App.CanImportConfigurationSnippet(PluginConfigurationObjectType.DOCUMENT_TEMPLATE))
            return;

        var addedDocumentTemplate = (DocumentTemplate)dialogResult.Data!;
        addedDocumentTemplate = addedDocumentTemplate with { Num = this.SettingsManager.ConfigurationData.NextDocumentTemplateNum++ };

        this.SettingsManager.ConfigurationData.DocumentTemplates.Add(addedDocumentTemplate);

        await this.SettingsManager.StoreSettings();
        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }
}