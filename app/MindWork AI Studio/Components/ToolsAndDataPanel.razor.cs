using AIStudio.Dialogs.Settings;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

/// <summary>
/// The panel below the message field of the chat, which chooses the tools and the data sources the AI
/// may use in the chat.
/// </summary>
/// <remarks>
/// It replaces the two buttons of tools and data sources the chat had before. The page of the data
/// sources is <see cref="DataSourceSelection"/> in its selection mode, so they are searched exactly as
/// before. The page of a tool shows only what concerns this chat. The settings of a tool apply to every
/// chat, so the page opens them in <see cref="ToolSettingsDialog"/>, as the settings of the app do;
/// changing them from inside one chat would change all the others unnoticed. The assistants keep their
/// <see cref="ToolSelection"/>.<br/><br/>
/// The question mark beside the name of a tool or of the data sources offers requests to try, see
/// <see cref="HelpTooltip"/>. A click on one switches the row on, closes the panel, and hands the
/// request to the chat through RequestChosen.
/// </remarks>
public partial class ToolsAndDataPanel : MSGComponentBase
{
    /// <summary>
    /// The ID of the row of the data sources, which no tool can have.
    /// </summary>
    private const string DATA_SOURCES_ROW_ID = "";

    [Parameter]
    public required AIStudio.Settings.Provider LLMProvider { get; set; }

    /// <summary>
    /// Whether the panel offers the tools.
    /// </summary>
    [Parameter]
    public bool AreToolsShown { get; set; }

    /// <summary>
    /// Whether the panel offers the data sources.
    /// </summary>
    [Parameter]
    public bool AreDataSourcesShown { get; set; }

    /// <summary>
    /// Where the chat may still send data, because of the mailboxes it read from.
    /// </summary>
    /// <remarks>
    /// The panel shows a tool this keeps back as unavailable, with the reason, the same way it does for
    /// a provider with too little confidence. Keeping the tool out of the request is the business of the
    /// tool registry and the tool executor; this only explains it.
    /// </remarks>
    [Parameter]
    public OutboundDataRequirement RequiredOutboundDataRestriction { get; set; } = OutboundDataRequirement.NONE;

    [Parameter]
    public HashSet<string> SelectedToolIds { get; set; } = [];

    [Parameter]
    public EventCallback<HashSet<string>> SelectedToolIdsChanged { get; set; }

    /// <summary>
    /// The folders Find Files searches in this chat, or null where the host keeps no folders.
    /// </summary>
    /// <remarks>
    /// With folders, the page of Find Files shows them, see ChatSearchFolderSelection.
    /// </remarks>
    [Parameter]
    public IReadOnlyList<string>? SearchFolders { get; set; }

    [Parameter]
    public EventCallback<List<string>> SearchFoldersChanged { get; set; }

    [Parameter]
    public required DataSourceOptions DataSourceOptions { get; set; }

    [Parameter]
    public EventCallback<DataSourceOptions> DataSourceOptionsChanged { get; set; }

    [Parameter]
    public IReadOnlyList<DataSourceAISelected> DataSourcesAISelected { get; set; } = [];

    /// <summary>
    /// Shows the choice without letting the user change it, such as while an answer is being written.
    /// </summary>
    /// <remarks>
    /// The answer reads the very choice the panel shows, so a change would reach it halfway. The settings
    /// of a tool still open: they belong to every chat, as they do from the settings of the app.
    /// </remarks>
    [Parameter]
    public bool ReadOnly { get; set; }

    /// <summary>
    /// Receives a request to try from the question mark of a tool or of the data sources.
    /// </summary>
    /// <remarks>
    /// The panel has already switched on what the request needs and closes; the request itself goes
    /// into the message field, unsent.
    /// </remarks>
    [Parameter]
    public EventCallback<string> RequestChosen { get; set; }

    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    private bool isOpen;
    private string searchText = string.Empty;
    private string shownRowId = DATA_SOURCES_ROW_ID;
    private IReadOnlyList<ToolCatalogItem> catalog = [];
    private DataSourceSelection? dataSourcePage;

    protected override void OnParametersSet()
    {
        this.SelectedToolIds = this.ToolRegistry.NormalizeSelection(this.SelectedToolIds);
        base.OnParametersSet();
    }

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        await base.OnInitializedAsync();
    }

    /// <summary>
    /// Whether the panel is open.
    /// </summary>
    public bool IsVisible => this.isOpen;

    /// <summary>
    /// Closes the panel.
    /// </summary>
    public void Hide()
    {
        this.isOpen = false;
        this.StateHasChanged();
    }

    /// <summary>
    /// Shows other options on the page of the data sources, without handing them back to the chat.
    /// </summary>
    /// <remarks>
    /// The page exists only while the panel is open. When it is closed, there is nothing to change: the
    /// page reads the options of the chat when it opens.
    /// </remarks>
    public void ChangeDataSourceOptionsWithoutSaving(DataSourceOptions options, IReadOnlyList<DataSourceAISelected>? aiSelectedDataSources = null) => this.dataSourcePage?.ChangeOptionWithoutSaving(options, aiSelectedDataSources);

    /// <summary>
    /// The title of the panel and of its button, which names only what it offers.
    /// </summary>
    private string Title => (this.AreToolsShown, this.AreDataSourcesShown) switch
    {
        (true, true) => T("Tools and data sources"),
        (false, true) => T("Data sources"),
        _ => T("Tools"),
    };

    private string ButtonIcon => this.AreToolsShown ? AppIcons.TOOL : AppIcons.DATA_SOURCE;

    private ToolCallingAvailability ToolCallingAvailability => this.LLMProvider.GetToolCallingAvailability();

    private bool SupportsTools => this.ToolCallingAvailability.IsAvailable;

    private string UnsupportedToolsMessage => this.ToolCallingAvailability.Message;

    private ConfidenceLevel ProviderConfidence => this.LLMProvider == AIStudio.Settings.Provider.NONE
        ? ConfidenceLevel.NONE
        : this.LLMProvider.UsedLLMProvider.GetConfidence(this.SettingsManager).Level;

    private bool IsDataSourcePageShown => this.AreDataSourcesShown && this.shownRowId == DATA_SOURCES_ROW_ID;

    /// <summary>
    /// Whether the row of the data sources matches the search: by its own name, or by the name of one
    /// of the data sources, which its page then shows.
    /// </summary>
    private bool DataSourcesRowMatches => this.Matches(T("Data sources")) || this.SettingsManager.ConfigurationData.DataSources.Any(source => this.Matches(source.Name));

    /// <summary>
    /// The mailboxes the mail tools read, which the page of these tools lists.
    /// </summary>
    private IReadOnlyList<DataSourceMailbox> Mailboxes => this.SettingsManager.ConfigurationData.Mailboxes;

    private static string GetConfidenceName(ConfidenceLevel level) => level.Name;

    private string GetConfidenceStyle(ConfidenceLevel level) => $"{level.SetColorStyle(this.SettingsManager)} flex-shrink: 0;";

    private ToolCatalogItem? ShownTool => this.catalog.FirstOrDefault(item => item.Id == this.shownRowId);

    /// <summary>
    /// What the panel has switched on, in a few words below the list.
    /// </summary>
    private string Summary
    {
        get
        {
            var parts = new List<string>(2);
            if (this.AreDataSourcesShown)
                parts.Add(this.DataSourceOptions.DisableDataSources ? T("Data sources off") : T("Data sources on"));

            if (this.AreToolsShown)
            {
                var toolCount = this.catalog.Count(item => this.SelectedToolIds.Contains(item.Id));
                parts.Add(toolCount switch
                {
                    0 => T("No tool"),
                    1 => T("1 tool"),
                    _ => string.Format(T("{0} tools"), toolCount.CompactCount()),
                });
            }

            return string.Join(" · ", parts);
        }
    }

    private string RowClasses(string rowId, bool isUnavailable)
    {
        var classes = "tools-data-row";
        if (this.shownRowId == rowId)
            classes += " is-shown";

        if (isUnavailable)
            classes += " is-unavailable";

        return classes;
    }

    /// <summary>
    /// Whether a row matches the search, by its name.
    /// </summary>
    private bool Matches(string name) => string.IsNullOrWhiteSpace(this.searchText) || name.Contains(this.searchText.Trim(), StringComparison.CurrentCultureIgnoreCase);

    /// <summary>
    /// The tools the list shows: those which match the search, by name or by what they do.
    /// </summary>
    private List<ToolCatalogItem> GetListedTools() => [..this.catalog.Where(item => this.Matches(item.DisplayName) || this.Matches(item.Description))];

    private bool IsSelectable(ToolCatalogItem item) => ToolSelectionRules.IsSelectable(item, this.ProviderConfidence, this.RequiredOutboundDataRestriction.Restriction);

    /// <summary>
    /// Whether the checkbox of a tool cannot be switched right now.
    /// </summary>
    /// <remarks>
    /// When the tool itself cannot be selected right now, see ToolSelectionRules.IsSelectable, an
    /// answer is being written, or the model cannot call tools in the first place.
    /// </remarks>
    private bool IsToolRowDisabled(ToolCatalogItem item) => !this.IsSelectable(item) || this.ReadOnly || !this.SupportsTools;

    /// <summary>
    /// Every reason why the tool cannot be selected right now, as one text.
    /// </summary>
    private string GetUnavailableText(ToolCatalogItem item)
    {
        var text = item.GetUnavailableText(this.ProviderConfidence, this.RequiredOutboundDataRestriction, this.SettingsManager.ConfigurationData);
        return this.SupportsTools ? text : string.Join(' ', new[] { this.UnsupportedToolsMessage, text }.Where(part => part.Length > 0));
    }

    private async Task TogglePanelAsync()
    {
        this.isOpen = !this.isOpen;
        if (!this.isOpen)
            return;

        //
        // The panel opens on the first row of its list, the data sources when it offers them:
        //
        this.searchText = string.Empty;
        await this.LoadCatalogAsync();
        this.shownRowId = this.AreDataSourcesShown ? DATA_SOURCES_ROW_ID : this.catalog.FirstOrDefault()?.Id ?? DATA_SOURCES_ROW_ID;
    }

    private async Task LoadCatalogAsync()
    {
        this.catalog = this.AreToolsShown ? await this.ToolRegistry.GetCatalogAsync(Tools.Components.CHAT) : [];
    }

    private void ShowRow(string rowId) => this.shownRowId = rowId;

    /// <summary>
    /// Opens the settings of the mailboxes the mail tools search.
    /// </summary>
    /// <remarks>
    /// For now, the mailboxes are kept in the settings of the data sources, so this opens those. Once the
    /// mailboxes get a view of their own, the mail tools open that one instead. Nothing is left to do when
    /// the dialog closes: it sends CONFIGURATION_CHANGED, on which the panel reads the tools again.
    /// </remarks>
    private async Task OpenMailboxSettingsAsync()
    {
        var dialogReference = await this.DialogService.ShowAsync<SettingsDialogDataSources>(null, new DialogParameters(), DialogOptions.FULLSCREEN);
        await dialogReference.Result;
    }

    /// <summary>
    /// Opens the settings of a tool, which apply to every chat.
    /// </summary>
    /// <remarks>
    /// The same dialog as in the settings of the app and in the tool selection of the assistants. The
    /// tools are read again afterward, since a saved setting can make a tool ready, or no longer so.
    /// </remarks>
    private async Task OpenToolSettingsAsync(ToolCatalogItem item)
    {
        var parameters = new DialogParameters<ToolSettingsDialog>
        {
            { x => x.CollectionId, item.Id },
        };

        var dialogReference = await this.DialogService.ShowAsync<ToolSettingsDialog>(null, parameters, DialogOptions.FULLSCREEN);
        await dialogReference.Result;
        await this.LoadCatalogAsync();
    }

    /// <summary>
    /// Whether what a tool still misses lies in the mailboxes: the mail tools need at least one.
    /// </summary>
    private bool MissesMailboxes(ToolCatalogItem item) => item.Id == ToolSelectionRules.MAILBOXES_COLLECTION_ID && this.Mailboxes.Count == 0;

    /// <summary>
    /// Whether the panel can lead to what a tool still misses: its mailboxes or its settings.
    /// </summary>
    private bool CanBeSetUp(ToolCatalogItem item) => this.MissesMailboxes(item) || item.HasSettings;

    /// <summary>
    /// Leads to what a tool still misses: the mailboxes for the mail tools while there is none, otherwise
    /// the settings of the tool.
    /// </summary>
    private Task SetUpToolAsync(ToolCatalogItem item) => this.MissesMailboxes(item)
        ? this.OpenMailboxSettingsAsync()
        : this.OpenToolSettingsAsync(item);

    /// <summary>
    /// The requests the question mark of a tool offers to try.
    /// </summary>
    /// <remarks>
    /// None while the tool cannot be used in this chat, for whatever reason its checkbox is locked, or
    /// while it still misses mailboxes: a request it cannot answer shows nothing of what it can do.
    /// </remarks>
    private IReadOnlyList<string> GetTryRequests(ToolCatalogItem item) => this.IsToolRowDisabled(item) || this.MissesMailboxes(item) ? [] : item.TryRequests;

    /// <summary>
    /// Tries a tool with one of its requests: switched on for this chat when it was off, and the
    /// request in the message field.
    /// </summary>
    private async Task TryToolAsync(ToolCatalogItem item, string request)
    {
        if (!this.SelectedToolIds.Contains(item.Id))
            await this.ToolCheckedAsync(item, true);

        await this.HandRequestOnAsync(request);
    }

    /// <summary>
    /// Tries the data sources with one of the requests of their page: switched on for this chat when
    /// they were off, and the request in the message field.
    /// </summary>
    private async Task TryDataSourcesAsync(string request)
    {
        if (this.DataSourceOptions.DisableDataSources)
            await this.DataSourcesCheckedAsync(true);

        await this.HandRequestOnAsync(request);
    }

    /// <summary>
    /// Closes the panel and hands a request on, so the message field which receives it is in view.
    /// </summary>
    private async Task HandRequestOnAsync(string request)
    {
        this.Hide();
        await this.RequestChosen.InvokeAsync(request);
    }

    /// <summary>
    /// Switches the data sources on or off with the checkbox of their row.
    /// </summary>
    /// <remarks>
    /// The page shown stays as it is, as with the checkbox of a tool: switching several rows in a row
    /// would otherwise turn the page each time. A click on the name shows the page.
    /// </remarks>
    private async Task DataSourcesCheckedAsync(bool isChecked)
    {
        if (this.ReadOnly)
            return;

        this.DataSourceOptions.DisableDataSources = !isChecked;
        await this.DataSourceOptionsChanged.InvokeAsync(this.DataSourceOptions);
    }

    /// <summary>
    /// Switches a tool with the checkbox of its row, without showing its details.
    /// </summary>
    private async Task ToolCheckedAsync(ToolCatalogItem item, bool isChecked)
    {
        if (this.IsToolRowDisabled(item))
            return;

        if (isChecked && !this.ToolRegistry.IsToolActive(item.Id))
            return;

        var updated = new HashSet<string>(this.SelectedToolIds, StringComparer.Ordinal);
        if (isChecked)
            updated.Add(item.Id);
        else
            updated.Remove(item.Id);

        updated = this.ToolRegistry.NormalizeSelection(updated);
        this.SelectedToolIds = updated;
        await this.SelectedToolIdsChanged.InvokeAsync(updated);
    }

    #region Overrides of MSGComponentBase

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            case Event.CONFIGURATION_CHANGED when this.isOpen:
                await this.LoadCatalogAsync();
                await this.InvokeAsync(this.StateHasChanged);
                break;
        }
    }

    #endregion
}