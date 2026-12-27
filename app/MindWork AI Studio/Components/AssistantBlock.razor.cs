using AIStudio.Dialogs.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.Imports;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Web;

using Microsoft.AspNetCore.Components;
using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

public partial class AssistantBlock<TSettings> : MSGComponentBase, IAssistantCategoryMember where TSettings : IComponent
{
    /// <summary>
    /// Describes the assistant session indicator shown on top of the assistant icon.
    /// </summary>
    /// <param name="Icon">The icon that communicates the session status.</param>
    /// <param name="Color">The color that communicates the session status.</param>
    /// <param name="Tooltip">The tooltip text that explains the session status.</param>
    private sealed record AssistantSessionIndicatorData(string Icon, Color Color, string Tooltip);

    [Parameter]
    public string Name { get; set; } = string.Empty;

    [Parameter]
    public string Description { get; set; } = string.Empty;

    [Parameter]
    public string Icon { get; set; } = AppIcons.ASSISTANT_FALLBACK;

    [Parameter]
    public string ButtonText { get; set; } = "Start";

    [Parameter]
    public string Link { get; set; } = string.Empty;

    [Parameter]
    public EventCallback OnClick { get; set; }

    [Parameter]
    public bool Disabled { get; set; }

    [Parameter]
    public RenderFragment? SecurityBadge { get; set; }

    [Parameter]
    public RenderFragment? AdditionalActions { get; set; }

    [Parameter]
    public Tools.Components Component { get; set; } = Tools.Components.NONE;

    /// <summary>
    /// Gets or sets the optional assistant session instance ID represented by this block.
    /// </summary>
    [Parameter]
    public string AssistantSessionInstanceId { get; set; } = string.Empty;

    [Parameter]
    public PreviewFeatures RequiredPreviewFeature { get; set; } = PreviewFeatures.NONE;

    /// <summary>
    /// Gets or sets the assistant category this block belongs to, if any.
    /// </summary>
    [CascadingParameter]
    public AssistantCategoryBlock? CategoryBlock { get; set; }

    [Inject]
    private ILogger<AssistantBlock<TSettings>> Logger { get; init; } = null!;

    [Inject]
    private MudTheme ColorTheme { get; init; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private AssistantSessionService AssistantSessionService { get; init; } = null!;

    [Inject]
    private MediaTranscriptionService MediaTranscriptionService { get; init; } = null!;

    [Inject]
    private WebContentImportService WebContentImportService { get; init; } = null!;

    private async Task OpenSettingsDialog()
    {
        if (!this.HasSettingsPanel)
            return;

        var dialogParameters = new DialogParameters();

        await this.DialogService.ShowAsync<TSettings>(T("Open Settings"), dialogParameters, DialogOptions.FULLSCREEN);
    }

    private string BorderColor => this.AssistantSessionSnapshot?.IsActive is true || this.MediaImportSnapshot?.IsBusy is true || this.HasRunningWebContentImport ?this.ColorTheme.GetActivityIndicatorColor(this.SettingsManager) : this.SettingsManager.IsDarkMode switch
    {
        true => this.ColorTheme.GetCurrentPalette(this.SettingsManager).GrayDefault,
        false => this.ColorTheme.GetCurrentPalette(this.SettingsManager).GrayDefault,
    };

    private string BlockStyle => $"border-width: 3px; border-color: {this.BorderColor}; border-radius: 12px; border-style: solid; width: 20em;";

    /// <inheritdoc />
    public bool IsVisible => this.SettingsManager.IsAssistantVisible(this.Component, assistantName: this.Name, requiredPreviewFeature: this.RequiredPreviewFeature);

    private bool HasSettingsPanel => typeof(TSettings) != typeof(NoSettingsPanel);

    private bool HasStartAction => this.OnClick.HasDelegate;

    /// <summary>
    /// Gets the newest assistant session snapshot represented by this block.
    /// </summary>
    /// <remarks>
    /// One which waits for a confirmation comes first: an assistant may run several sessions at once, such as the chats
    /// of the BeyondFacts Lab, and a newer one must not hide that the user is needed.
    /// </remarks>
    private AssistantSessionSnapshot? AssistantSessionSnapshot => this.AssistantSessionService.GetSnapshots()
        .Where(snapshot => string.IsNullOrWhiteSpace(this.AssistantSessionInstanceId) ? snapshot.Key.Component == this.Component : snapshot.Key.InstanceId == this.AssistantSessionInstanceId)
        .OrderByDescending(snapshot => snapshot.IsWaitingForToolApproval)
        .FirstOrDefault();

    private ImportOwner CurrentImportOwner => ImportOwner.ForAssistant(new AssistantSessionKey(this.Component, this.AssistantSessionInstanceId));

    private MediaImportSnapshot? MediaImportSnapshot => this.MediaTranscriptionService.GetSnapshots()
        .FirstOrDefault(snapshot => this.OwnedByThisBlock(snapshot.Owner));

    /// <summary>
    /// Gets whether an import owner belongs to the assistant represented by this block.
    /// </summary>
    /// <remarks>
    /// Owners that persist their own sources are keyed by the stored document rather than by an
    /// assistant session, so this block aggregates all of them for its component. Without a session
    /// instance we aggregate every owner of the component, otherwise we match the exact owner.
    /// </remarks>
    /// <param name="owner">The import owner to test.</param>
    /// <returns><c>true</c> when this block represents the owner.</returns>
    private bool OwnedByThisBlock(ImportOwner owner)
    {
        if (owner.Kind.PersistsOwnSources)
            return owner.Kind == this.Component.ImportOwnerKind;

        if (string.IsNullOrWhiteSpace(this.AssistantSessionInstanceId))
            return owner.Kind is ImportOwnerKind.ASSISTANT && owner.Id.StartsWith($"{this.Component}:", StringComparison.Ordinal);

        return owner == this.CurrentImportOwner;
    }

    /// <summary>
    /// Gets the assistant session indicator shown on top of the assistant icon.
    /// </summary>
    private AssistantSessionIndicatorData? AssistantSessionIndicator => this.MediaImportSnapshot?.Status switch
    {
        MediaImportStatus.QUEUED or MediaImportStatus.RUNNING or MediaImportStatus.CANCELING => new(AppIcons.RUNNING, Color.Info, this.T("Media is still being prepared.")),
        MediaImportStatus.SUCCEEDED => new(AppIcons.SUCCESS, Color.Success, this.T("The media transcript is ready.")),
        MediaImportStatus.WARNING => new(AppIcons.WARNING, Color.Warning, this.TA("Media transcription completed with a warning. Open the assistant to review it.")),
        MediaImportStatus.FAILED => new(AppIcons.ERROR, Color.Error, this.TA("Media transcription failed. Open the assistant to review it.")),
        MediaImportStatus.CANCELLED => new(AppIcons.CANCELED, Color.Warning, this.TA("Media transcription was canceled. Open the assistant to review it.")),
        
        _ => this.AssistantSessionIndicatorWithoutMedia,
    };

    /// <summary>
    /// Gets the indicator of the assistant session. A tool call which waits for a confirmation comes first, since the
    /// assistant cannot continue without the user. Otherwise, web content for the assistant which is still loading counts
    /// as running as well.
    /// </summary>
    private AssistantSessionIndicatorData? AssistantSessionIndicatorWithoutMedia
    {
        get
        {
            if (this.AssistantSessionSnapshot is { IsWaitingForToolApproval: true })
                return new(AppIcons.TOOL_CALL_AWAITS_CONFIRMATION, Color.Warning, this.TA("The assistant is waiting for you to confirm a tool call."));

            return this.HasRunningWebContentImport ? this.RunningIndicator : this.AssistantSessionIndicatorByStatus;
        }
    }

    private AssistantSessionIndicatorData? AssistantSessionIndicatorByStatus => this.AssistantSessionSnapshot?.Status switch
    {
        AssistantSessionStatus.RUNNING or AssistantSessionStatus.CANCELING => this.RunningIndicator,
        AssistantSessionStatus.COMPLETED => new(AppIcons.SUCCESS, Color.Success, this.T("The result is ready.")),
        AssistantSessionStatus.FAILED => new(AppIcons.ERROR, Color.Error, this.TA("Assistant failed. Open it to review the result.")),
        AssistantSessionStatus.CANCELED => new(AppIcons.CANCELED, Color.Warning, this.TA("Assistant was canceled. Open it to review the result.")),
        _ => null,
    };

    private AssistantSessionIndicatorData RunningIndicator => new(AppIcons.RUNNING, Color.Info, this.T("Assistant is still running."));

    /// <summary>
    /// Gets whether one of the web content readers of the assistant is loading a page, see WebContentImportService.
    /// </summary>
    private bool HasRunningWebContentImport => this.WebContentImportService.GetSnapshots().Any(snapshot => this.OwnedByThisBlock(snapshot.Target.Owner));

    protected override async Task OnInitializedAsync()
    {
        this.MediaTranscriptionService.StateChanged += this.OnImportStateChanged;
        this.WebContentImportService.StateChanged += this.OnImportStateChanged;
        this.CategoryBlock?.RegisterAssistant(this);
        this.WarnAboutAnotherCategory();
        await base.OnInitializedAsync();
    }

    /// <summary>
    /// Reports a built-in assistant which the page shows in another section than its category.
    /// </summary>
    /// <remarks>
    /// The category of a built-in assistant is stated in code, see Components.Category, and everything
    /// which offers assistants outside the assistants page relies on it. The page, though, places the
    /// assistant by its markup. Should both ever differ, a user would find the assistant in one category
    /// and lose it with another one, so we make sure that a developer notices it.
    /// </remarks>
    private void WarnAboutAnotherCategory()
    {
        var category = this.Component.Category;
        if (category is PluginCategory.NONE || this.CategoryBlock is null)
            return;

        if (new AssistantCategoryKey(category) != this.CategoryBlock.Category)
            this.Logger.LogError("The assistants page shows the assistant '{Component}' under the category '{PageCategory}', but its category is '{Category}'. Please move it into the section of its category.", this.Component, this.CategoryBlock.Category.Category, category);
    }

    /// <summary>
    /// Renders the block again when an import of its assistant changed, the transcription of a media file or the
    /// loading of web content.
    /// </summary>
    private void OnImportStateChanged(ImportOwner owner)
    {
        if (this.OwnedByThisBlock(owner))
            this.InvokeAsync(this.StateHasChanged).Observe($"{nameof(AssistantBlock<>)}: rendering an import change");
    }

    protected override void DisposeResources()
    {
        this.MediaTranscriptionService.StateChanged -= this.OnImportStateChanged;
        this.WebContentImportService.StateChanged -= this.OnImportStateChanged;
        this.CategoryBlock?.UnregisterAssistant(this);
        base.DisposeResources();
    }

    /// <summary>
    /// Refreshes the block when assistant session activity changes.
    /// </summary>
    /// <typeparam name="T">The message payload type.</typeparam>
    /// <param name="sendingComponent">The component that sent the message, if any.</param>
    /// <param name="triggeredEvent">The event that was triggered.</param>
    /// <param name="data">The message payload.</param>
    /// <returns>A task that completes after the message was processed.</returns>
    protected override Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        if (triggeredEvent is Event.ASSISTANT_SESSION_CHANGED or Event.ASSISTANT_SESSION_FINISHED)
            this.StateHasChanged();

        return base.ProcessIncomingMessage(sendingComponent, triggeredEvent, data);
    }
}