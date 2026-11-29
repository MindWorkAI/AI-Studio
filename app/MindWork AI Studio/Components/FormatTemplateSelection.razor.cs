using AIStudio.Dialogs.Settings;
using AIStudio.Settings;
using AIStudio.Tools.Rust;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Chooses one of the format templates of a kind, e.g., the PowerPoint template of the Slide
/// Assistant, and leads to their management.
/// </summary>
/// <remarks>
/// The choice is the ID of the template, see ConfigurationSelectDataFactory.GetFormatTemplatesData,
/// which the settings of an assistant share. An ID which names no template of the kind shows as no
/// template, but stays the choice until the user picks another one: a choice which an organization locked
/// may name a template which comes back, e.g., once its configuration is complete again. The export menu of
/// an answer lists the Word templates itself, as entries of a menu, with the same helpers, see
/// FormatTemplateExtensions.
/// </remarks>
public partial class FormatTemplateSelection : MSGComponentBase
{
    /// <summary>
    /// The ID of the chosen template; empty for no template.
    /// </summary>
    [Parameter]
    public string FormatTemplateId { get; set; } = string.Empty;

    [Parameter]
    public EventCallback<string> FormatTemplateIdChanged { get; set; }

    /// <summary>
    /// The kind of template to choose from, one of the children of FileTypes.FORMAT_TEMPLATE.
    /// </summary>
    [Parameter]
    public FileTypeFilter Kind { get; set; } = FileTypes.FORMAT_TEMPLATE;

    [Parameter]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    public string Icon { get; set; } = AppIcons.FORMAT_TEMPLATE;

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
    private string ShownFormatTemplateId => this.options.Where(option => string.Equals(option.Value, this.FormatTemplateId, StringComparison.OrdinalIgnoreCase)).Select(option => option.Value).FirstOrDefault() ?? string.Empty;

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

    private void BuildOptions() => this.options = ConfigurationSelectDataFactory.GetFormatTemplatesData(this.SettingsManager.ConfigurationData.FormatTemplates, this.Kind).ToList();

    private async Task SelectionChanged(string? formatTemplateId)
    {
        // A choice locked by the organization stays as it is:
        if (this.Disabled)
            return;

        this.FormatTemplateId = formatTemplateId ?? string.Empty;
        await this.FormatTemplateIdChanged.InvokeAsync(this.FormatTemplateId);
    }

    private string? ValidateChoice(string _) => this.Validation(this.FormatTemplateId);

    private string NameOf(string? formatTemplateId) => this.options.Where(option => string.Equals(option.Value, formatTemplateId ?? string.Empty, StringComparison.OrdinalIgnoreCase)).Select(option => option.Name).FirstOrDefault() ?? string.Empty;

    private string IconOf(string formatTemplateId)
    {
        if (string.IsNullOrWhiteSpace(formatTemplateId))
            return AppIcons.NO_TEMPLATE;

        return this.SettingsManager.ConfigurationData.FormatTemplates.FindServing(this.Kind, formatTemplateId)?.Icon ?? AppIcons.FORMAT_TEMPLATE;
    }

    private Task OpenSettingsDialog() => SettingsDialogFormatTemplates.ShowAsync(this.DialogService);
}