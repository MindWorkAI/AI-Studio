using AIStudio.Components;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// The values the lab suggests for empty fields of the form of a step, below the form, where the person takes them
/// over or dismisses them, and, in the steps which suggest from the material, the button which lets the lab look
/// through the material once more.
/// </summary>
/// <remarks>
/// The suggestions live in the work state of the step, see BflWorkState.FieldSuggestions; they come from the work
/// state and from the material, see BflFieldSuggestionGenerator. The component changes the form and the work state it
/// gets and stores the work state; the page stores the form and reads the work states again whenever a generator
/// stored suggestions. While the lab writes the work state of the step, its suggestions may change, so the buttons
/// wait. A suggestion from the material only adds to them, so the person may take over the others meanwhile.
/// </remarks>
public partial class BflFieldSuggestions : MSGComponentBase
{
    [Inject]
    private BeyondFactsLabStore Store { get; init; } = null!;

    [Inject]
    private BflWorkStateGenerator WorkStateGenerator { get; init; } = null!;

    [Inject]
    private BflFieldSuggestionGenerator SuggestionGenerator { get; init; } = null!;

    [Inject]
    private BflMaterialService MaterialService { get; init; } = null!;

    [Inject]
    private ILogger<BflFieldSuggestions> Logger { get; init; } = null!;

    /// <summary>
    /// Gets or sets the step whose suggestions the component shows.
    /// </summary>
    [Parameter, EditorRequired]
    public BflStepThreadLocation Location { get; set; } = null!;

    /// <summary>
    /// Gets or sets the work states of the preparation, by their steps; a step which is missing has a work state this
    /// version cannot open.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyDictionary<BflStep, BflWorkState> WorkStates { get; set; } = new Dictionary<BflStep, BflWorkState>();

    /// <summary>
    /// Gets or sets the form of the step.
    /// </summary>
    [Parameter, EditorRequired]
    public BflStepFormData Form { get; set; } = null!;

    /// <summary>
    /// Gets or sets the callback raised after the person took over suggestions into the form, which the parent then
    /// stores.
    /// </summary>
    [Parameter]
    public EventCallback FormChanged { get; set; }

    /// <summary>
    /// Gets or sets the callback raised after the work state was stored, with the preparation and its new time of
    /// change.
    /// </summary>
    [Parameter]
    public EventCallback<BflProject> WorkStateStored { get; set; }

    /// <summary>
    /// Gets or sets the provider of the preparation, which looks through the material.
    /// </summary>
    [Parameter, EditorRequired]
    public AIStudio.Settings.Provider Provider { get; set; } = Settings.Provider.NONE;

    /// <summary>
    /// Gets or sets why the provider cannot look through the material, or null when it can.
    /// </summary>
    [Parameter]
    public string? ProviderIssue { get; set; }

    /// <summary>
    /// Whether the component stores the work state right now.
    /// </summary>
    private bool isSaving;

    /// <summary>
    /// Whether the preparation has material this version can open.
    /// </summary>
    private bool hasMaterial;

    /// <summary>
    /// The preparation whose material hasMaterial describes, or null before the component looked.
    /// </summary>
    private Guid? materialProjectId;

    private BflWorkState? WorkState => this.WorkStates.GetValueOrDefault(this.Location.Step);

    private IReadOnlyList<BflFieldSuggestion> Suggestions => this.WorkState?.OpenSuggestions(this.Location.Step, this.Form) ?? [];

    private bool IsBusy => this.isSaving || this.WorkStateGenerator.IsRunning(this.Location);

    private bool IsSuggesting => this.SuggestionGenerator.IsRunning(this.Location);

    private bool CanSuggest => !this.IsBusy && !this.IsSuggesting && this.ProviderIssue is null && this.hasMaterial && BflFieldSuggestionGenerator.HasFieldsToSuggest(this.Location.Step, this.Form);

    /// <summary>
    /// Gets what the button which lets the lab look through the material does, or why it cannot.
    /// </summary>
    private string SuggestionHint
    {
        get
        {
            if (!this.hasMaterial)
                return TA("Add material first, such as an invitation or a paper, which the lab can look through.");

            if (!BflFieldSuggestionGenerator.HasFieldsToSuggest(this.Location.Step, this.Form))
                return TA("Your details have no empty field for which the lab could suggest a value.");

            return TA("The lab looks through your material for values of the empty fields of your details. You take over what fits.");
        }
    }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        this.MaterialService.MaterialsChanged += this.OnMaterialsChangedAsync;
        await base.OnInitializedAsync();
    }

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        if (this.materialProjectId != this.Location.ProjectId)
            await this.LoadHasMaterialAsync();
    }

    /// <inheritdoc />
    protected override void DisposeResources()
    {
        this.MaterialService.MaterialsChanged -= this.OnMaterialsChangedAsync;
        base.DisposeResources();
    }

    private void SuggestFromMaterial() => this.SuggestionGenerator.Start(this.Location, this.Provider);

    private Task CancelAsync() => this.SuggestionGenerator.CancelAsync(this.Location);

    /// <summary>
    /// Looks again whether the preparation has material, once its material changed.
    /// </summary>
    /// <param name="projectId">The ID of the preparation whose material changed.</param>
    private Task OnMaterialsChangedAsync(Guid projectId)
    {
        if (projectId != this.Location.ProjectId)
            return Task.CompletedTask;

        return this.InvokeAsync(async () =>
        {
            await this.LoadHasMaterialAsync();
            this.StateHasChanged();
        });
    }

    /// <summary>
    /// Looks whether the preparation shown has material this version can open.
    /// </summary>
    private async Task LoadHasMaterialAsync()
    {
        var projectId = this.Location.ProjectId;
        try
        {
            this.hasMaterial = await this.SuggestionGenerator.HasMaterialAsync(projectId);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // The list of the material reports the same problem; the button only stays disabled:
            this.Logger.LogDebug(exception, "Could not find out whether a preparation of the BeyondFacts Lab has material.");
            this.hasMaterial = false;
        }

        this.materialProjectId = projectId;
    }

    private Task TakeOverAsync(BflFieldSuggestion suggestion) => this.TakeOverAsync([suggestion]);

    private Task TakeOverAllAsync() => this.TakeOverAsync(this.Suggestions);

    /// <summary>
    /// Takes over suggestions into the form, stores the form through the parent, and forgets the suggestions.
    /// </summary>
    /// <param name="suggestions">The suggestions to take over.</param>
    private async Task TakeOverAsync(IReadOnlyList<BflFieldSuggestion> suggestions)
    {
        if (this.WorkState is not { } workState || suggestions.Count is 0)
            return;

        foreach (var suggestion in suggestions)
        {
            var maxLength = suggestion.Field.Kind.MaxLength;
            this.Form.Set(suggestion.Field.Id, suggestion.Value.Length > maxLength ? suggestion.Value[..maxLength] : suggestion.Value);
            workState.FieldSuggestions.Remove(suggestion.Field.Id);
        }

        await this.FormChanged.InvokeAsync();
        await this.SaveAsync(workState);
    }

    private async Task DismissAsync(BflFieldSuggestion suggestion)
    {
        if (this.WorkState is not { } workState)
            return;

        workState.FieldSuggestions.Remove(suggestion.Field.Id);
        await this.SaveAsync(workState);
    }

    /// <summary>
    /// Stores the work state and tells the page.
    /// </summary>
    /// <param name="workState">The work state.</param>
    private async Task SaveAsync(BflWorkState workState)
    {
        this.isSaving = true;
        try
        {
            var project = await this.Store.SaveWorkStateAsync(this.Location.ProjectId, this.Location.Step, workState);
            await this.WorkStateStored.InvokeAsync(project);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            this.Logger.LogError(exception, "Could not save the suggestions for the details of a step in the BeyondFacts Lab.");
            await this.MessageBus.SendError(new(AppIcons.SAVE_FAILED, TA("AI Studio could not save the suggestions. Please try again.")));
        }
        finally
        {
            this.isSaving = false;
        }
    }
}