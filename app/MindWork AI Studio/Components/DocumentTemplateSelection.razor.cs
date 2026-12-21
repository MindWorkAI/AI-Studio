using AIStudio.Dialogs.Settings;
using AIStudio.Settings;
using AIStudio.Tools.Rust;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Chooses one of the document templates of a kind, e.g., the PowerPoint template of the Slide
/// Assistant, and leads to their management.
/// </summary>
/// <remarks>
/// The choice is the ID of the template, see ConfigurationSelectDataFactory.GetDocumentTemplatesData,
/// which the settings of an assistant share. An ID which names no template of the kind shows as no
/// template, but stays the choice until the user picks another one: a choice which an organization locked
/// may name a template which comes back, e.g., once its configuration is complete again. The export menu of
/// an answer lists the Word templates itself, as entries of a menu, with the same helpers, see
/// DocumentTemplateExtensions.
/// </remarks>
public partial class DocumentTemplateSelection : MSGComponentBase
{
    /// <summary>
    /// The ID of the chosen template; empty for no template.
    /// </summary>
    [Parameter]
    public string DocumentTemplateId { get; set; } = string.Empty;

    [Parameter]
    public EventCallback<string> DocumentTemplateIdChanged { get; set; }

    /// <summary>
    /// The kind of template to choose from, one of the children of FileTypes.DOCUMENT_TEMPLATE.
    /// </summary>
    [Parameter]
    public FileTypeFilter Kind { get; set; } = FileTypes.DOCUMENT_TEMPLATE;

    [Parameter]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    public string Icon { get; set; } = AppIcons.DOCUMENT_TEMPLATE;

    /// <summary>
    /// Checks the choice; it gets the ID of the chosen template.
    /// </summary>
    [Parameter]
    public Func<string, string?> Validation { get; set; } = _ => null;

    [Parameter]
    public bool Disabled { get; set; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    /// <summary>
    /// The entries to choose from, built anew when the kind or the templates change rather than with each render,
    /// where the select asks for the name of every entry.
    /// </summary>
    private IReadOnlyList<ConfigurationSelectData<string>> options = [];

    /// <summary>
    /// The entry the select shows: no template for an ID which names no template of the kind.
    /// </summary>
    private string ShownDocumentTemplateId => this.options.Where(option => string.Equals(option.Value, this.DocumentTemplateId, StringComparison.OrdinalIgnoreCase)).Select(option => option.Value).FirstOrDefault() ?? string.Empty;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED, Event.PLUGINS_RELOADED ]);
        await base.OnInitializedAsync();
    }

    protected override void OnParametersSet()
    {
        this.BuildOptions();
        base.OnParametersSet();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        // A template may come, go, or get another name meanwhile, e.g., in the management this selection leads to:
        if (triggeredEvent is Event.CONFIGURATION_CHANGED or Event.PLUGINS_RELOADED)
        {
            this.BuildOptions();
            this.StateHasChanged();
        }

        return Task.CompletedTask;
    }

    #endregion

    private void BuildOptions() => this.options = ConfigurationSelectDataFactory.GetDocumentTemplatesData(this.SettingsManager.ConfigurationData.DocumentTemplates, this.Kind).ToList();

    private async Task SelectionChanged(string? documentTemplateId)
    {
        // A choice locked by the organization stays as it is:
        if (this.Disabled)
            return;

        this.DocumentTemplateId = documentTemplateId ?? string.Empty;
        await this.DocumentTemplateIdChanged.InvokeAsync(this.DocumentTemplateId);
    }

    private string? ValidateChoice(string _) => this.Validation(this.DocumentTemplateId);

    private string NameOf(string? documentTemplateId) => this.options.Where(option => string.Equals(option.Value, documentTemplateId ?? string.Empty, StringComparison.OrdinalIgnoreCase)).Select(option => option.Name).FirstOrDefault() ?? string.Empty;

    private string IconOf(string documentTemplateId)
    {
        if (string.IsNullOrWhiteSpace(documentTemplateId))
            return AppIcons.NO_TEMPLATE;

        return this.SettingsManager.ConfigurationData.DocumentTemplates.FindServing(this.Kind, documentTemplateId)?.Icon ?? AppIcons.DOCUMENT_TEMPLATE;
    }

    private Task OpenSettingsDialog() => SettingsDialogDocumentTemplates.ShowAsync(this.DialogService);
}