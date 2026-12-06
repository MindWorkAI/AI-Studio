using AIStudio.Components;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs.Settings;

/// <summary>
/// Shows and saves the settings of one entry of the tool catalog.
/// </summary>
/// <remarks>
/// The fields themselves are those of <see cref="ToolSettingsForm"/>. The dialog adds the description
/// of the entry and whether it is switched off. The settings of the app, the tool selection of the
/// assistants, and the panel of tools and data sources in the chat all open it.
/// </remarks>
public partial class ToolSettingsDialog : SettingsDialogBase
{
    /// <summary>
    /// The ID of the collection whose settings to show. The ID of one of its tools stands for the whole collection.
    /// </summary>
    [Parameter]
    public string CollectionId { get; set; } = string.Empty;

    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    private ToolCatalogItem? item;
    private ToolSettingsForm? form;

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        this.item = await this.ToolRegistry.GetCatalogItemAsync(this.CollectionId);
    }

    /// <summary>
    /// Whether the user switched this tool off, and nothing but the user.
    /// </summary>
    /// <remarks>
    /// When the organization switched it off as well, that is what the dialog says: switching it on
    /// again would not help the user.
    /// </remarks>
    private bool IsSwitchedOffByUser => this.item?.SwitchOffReason is ToolOfferBlockReason.TOOL_SWITCHED_OFF_BY_USER;

    /// <summary>
    /// Saves the settings, and closes the dialog once they are saved.
    /// </summary>
    /// <remarks>
    /// The form keeps the dialog open while a tool is not satisfied, and says why.
    /// </remarks>
    private async Task Save()
    {
        if (this.form is null)
            return;

        if (await this.form.SaveAsync())
            this.MudDialog.Close();
    }
}