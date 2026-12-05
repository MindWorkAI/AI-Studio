using AIStudio.Components;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// The values the lab suggests for empty fields of the form of a step, below the form, where the person takes them
/// over or dismisses them.
/// </summary>
/// <remarks>
/// The suggestions live in the work state of the step, see BflWorkState.FieldSuggestions. The component changes the
/// form and the work state it gets and stores the work state; the page stores the form. While the lab writes the work
/// state of the step, its suggestions may change, so the buttons wait.
/// </remarks>
public partial class BflFieldSuggestions : MSGComponentBase
{
    [Inject]
    private BeyondFactsLabStore Store { get; init; } = null!;

    [Inject]
    private BflWorkStateGenerator WorkStateGenerator { get; init; } = null!;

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
    /// Whether the component stores the work state right now.
    /// </summary>
    private bool isSaving;

    private BflWorkState? WorkState => this.WorkStates.GetValueOrDefault(this.Location.Step);

    private IReadOnlyList<BflFieldSuggestion> Suggestions => this.WorkState?.OpenSuggestions(this.Location.Step, this.Form) ?? [];

    private bool IsBusy => this.isSaving || this.WorkStateGenerator.IsRunning(this.Location);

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