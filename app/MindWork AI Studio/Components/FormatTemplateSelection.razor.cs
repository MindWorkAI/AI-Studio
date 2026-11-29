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
/// The choice is the path of the file of the template, see ConfigurationSelectDataFactory.GetFormatTemplatesData,
/// which the settings of an assistant share. The export menu of an answer lists the Word templates
/// itself, as entries of a menu, with the same helpers, see FormatTemplateExtensions.
/// </remarks>
public partial class FormatTemplateSelection : MSGComponentBase
{
    /// <summary>
    /// The path of the file of the chosen template; empty for no template.
    /// </summary>
    [Parameter]
    public string FilePath { get; set; } = string.Empty;

    [Parameter]
    public EventCallback<string> FilePathChanged { get; set; }

    /// <summary>
    /// The kind of template to choose from, one of the children of FileTypes.FORMAT_TEMPLATE.
    /// </summary>
    [Parameter]
    public FileTypeFilter Kind { get; set; } = FileTypes.FORMAT_TEMPLATE;

    [Parameter]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    public string Icon { get; set; } = AppIcons.FORMAT_TEMPLATE;

    [Parameter]
    public Func<string, string?> Validation { get; set; } = _ => null;

    [Parameter]
    public bool Disabled { get; set; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    /// <summary>
    /// The entries to choose from, built anew when the choice, the kind, or the templates change rather than with
    /// each render, where the select asks for the name of every entry.
    /// </summary>
    private IReadOnlyList<ConfigurationSelectData<string>> options = [];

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

    private void BuildOptions() => this.options = ConfigurationSelectDataFactory.GetFormatTemplatesData(this.SettingsManager.ConfigurationData.FormatTemplates, this.Kind, this.FilePath).ToList();

    private async Task SelectionChanged(string? filePath)
    {
        // A choice locked by the organization stays as it is:
        if (this.Disabled)
            return;

        this.FilePath = filePath ?? string.Empty;
        this.BuildOptions();
        await this.FilePathChanged.InvokeAsync(this.FilePath);
    }

    private string NameOf(string? filePath)
    {
        var path = filePath ?? string.Empty;
        foreach (var option in this.options)
            if (FilePathComparer.INSTANCE.Equals(option.Value, path))
                return option.Name;

        return Path.GetFileName(path);
    }

    private string IconOf(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return AppIcons.NO_TEMPLATE;

        return this.SettingsManager.ConfigurationData.FormatTemplates.Serving(this.Kind).FirstOrDefault(formatTemplate => FilePathComparer.INSTANCE.Equals(formatTemplate.FilePath, filePath))?.Icon ?? AppIcons.FORMAT_TEMPLATE;
    }

    private Task OpenSettingsDialog() => SettingsDialogFormatTemplates.ShowAsync(this.DialogService);
}