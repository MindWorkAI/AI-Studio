using AIStudio.Dialogs.Settings;
using AIStudio.Settings;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The entries of an export menu for the document formats, e.g., Word or PDF, which every place exporting a result
/// as a document shares, e.g., an answer in the chat or a result of the BeyondFacts Lab.
/// </summary>
/// <remarks>
/// A format which takes templates opens a menu of its own: it leads to the management of the templates, exports
/// without a template, and lists the document templates of its kind. The entries follow changes of the templates by
/// themselves, so the place which shows the menu needs to know nothing about them.
/// </remarks>
public partial class DocumentFormatMenuItems : MSGComponentBase
{
    /// <summary>
    /// Called with the format and the template the user chose.
    /// </summary>
    [Parameter]
    public EventCallback<DocumentExportChoice> OnExport { get; set; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED, Event.PLUGINS_RELOADED ]);
        await base.OnInitializedAsync();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        // A template may come, go, or get another name meanwhile, e.g., in the management this menu leads to:
        if (triggeredEvent is Event.CONFIGURATION_CHANGED or Event.PLUGINS_RELOADED)
            this.StateHasChanged();

        return Task.CompletedTask;
    }

    #endregion

    private IEnumerable<DocumentTemplate> DocumentTemplatesFor(FileExportFormat format) => format.DocumentTemplateFilter is { } kind ? this.SettingsManager.ConfigurationData.DocumentTemplates.Serving(kind) : [];

    private Task Export(FileExportFormat format, DocumentTemplate? documentTemplate = null) => this.OnExport.InvokeAsync(new(format, documentTemplate));

    private Task ManageDocumentTemplates() => SettingsDialogDocumentTemplates.ShowAsync(this.DialogService);
}