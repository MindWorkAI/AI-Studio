using System.Globalization;

using AIStudio.Components;
using AIStudio.Dialogs;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// The window "Another reality" in the step "Values and perspectives" of the BeyondFacts Lab: the person picks a
/// perspective of people whom they have considered little so far, reads a story from it, and thinks about it in the
/// conversation of the step.
/// </summary>
/// <remarks>
/// The stories come from BflStoryTeller, so that a search goes on while the person looks elsewhere; the window reads the
/// stories again whenever the teller says they changed. Every button which leads into the conversation sends a visible
/// message of the person there, so that the conversation knows what happened, and the page scrolls down to that message,
/// see EmbeddedChat.SendMessageAsync. The window is optional: it starts closed,
/// and the person may skip it. Whoever opens it while the field is empty gets a suggested perspective right away, and
/// "Another perspective" closes the stories, so that the new perspective in the field catches the eye.
/// </remarks>
public partial class BflOtherReality : MSGComponentBase
{
    [Inject]
    private BeyondFactsLabStore Store { get; init; } = null!;

    [Inject]
    private BflStoryTeller Teller { get; init; } = null!;

    [Inject]
    private BflWebResearchConsent WebResearchConsent { get; init; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private ILogger<BflOtherReality> Logger { get; init; } = null!;

    /// <summary>
    /// Gets or sets the ID of the preparation whose stories the window shows.
    /// </summary>
    [Parameter, EditorRequired]
    public Guid ProjectId { get; set; }

    /// <summary>
    /// Gets or sets the forms of the preparation, by their steps, which tell what the search for a text receives.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyDictionary<BflStep, BflStepFormData> Forms { get; set; } = new Dictionary<BflStep, BflStepFormData>();

    /// <summary>
    /// Gets or sets the provider of the preparation, which tells the stories.
    /// </summary>
    [Parameter, EditorRequired]
    public AIStudio.Settings.Provider Provider { get; set; } = Settings.Provider.NONE;

    /// <summary>
    /// Gets or sets why the provider cannot tell stories, or null when it can.
    /// </summary>
    [Parameter]
    public string? ProviderIssue { get; set; }

    /// <summary>
    /// Gets or sets how the window sends a message of the person into the conversation of the step; it returns false
    /// when the conversation cannot take it right now. Without it, the window sends nothing.
    /// </summary>
    [Parameter]
    public Func<string, Task<bool>>? SendMessageAsync { get; set; }

    /// <summary>
    /// Gets or sets the callback raised after the window stored a story or the perspective, with the preparation and its
    /// new time of change.
    /// </summary>
    [Parameter]
    public EventCallback<BflProject> StoriesStored { get; set; }

    private static CultureInfo Culture => Tools.PluginSystem.I18N.I.Culture;

    /// <summary>
    /// The stories of the preparation; null while they are loading, or when this version cannot open them.
    /// </summary>
    private BflStoryCollection? stories;

    /// <summary>
    /// Whether this version of AI Studio cannot open the stories of the preparation, e.g., because they are damaged.
    /// </summary>
    private bool cannotOpen;

    /// <summary>
    /// The perspective in the field.
    /// </summary>
    private string perspective = string.Empty;

    /// <summary>
    /// Whether the window is open.
    /// </summary>
    private bool isExpanded;

    /// <summary>
    /// The story whose panel is open, or null while all are closed. A new story opens its panel.
    /// </summary>
    private Guid? expandedStoryId;

    /// <summary>
    /// Whether the search for a text can search the web with the provider, or null while nobody checked it.
    /// </summary>
    private BflResearchAvailability? availability;

    /// <summary>
    /// The preparation whose stories were loaded, to load again when the page shows another one.
    /// </summary>
    private Guid loadedProjectId;

    /// <summary>
    /// Gets what the window does right now; null while it does nothing.
    /// </summary>
    private BflStoryActivity? Activity => this.Teller.ActivityOf(this.ProjectId);

    /// <summary>
    /// Gets the stories, the newest first.
    /// </summary>
    private IReadOnlyList<BflStory> Stories => this.stories?.NewestFirst ?? [];

    /// <summary>
    /// Gets whether the window can ask the provider for something right now.
    /// </summary>
    private bool CanAsk => this.stories is not null && this.ProviderIssue is null && this.Activity is null;

    /// <summary>
    /// Gets whether the window can tell a story from the perspective in the field.
    /// </summary>
    private bool CanTell => this.CanAsk && this.perspective.Trim().Length is > 0 and <= BflStory.MAX_PERSPECTIVE_CHARACTERS;

    /// <summary>
    /// Gets whether the window can send a message into the conversation right now.
    /// </summary>
    private bool CanSend => this.SendMessageAsync is not null && this.ProviderIssue is null;

    /// <summary>
    /// Gets the topic of the event which the search for a text receives; empty when it receives only the perspective.
    /// </summary>
    private string SearchTopic => BflPromptComposer.StorySearchTopicOf(this.Forms);

    /// <summary>
    /// Gets what the window says about what a scene and the suggestion of a perspective receive, see
    /// BflPromptComposer.ComposeScene and ComposePerspectiveSuggestion, and what never reaches a story.
    /// </summary>
    private string ScenePrivacyText => string.Format(Culture, TA("For a scene, the model receives the perspective, the topic of the event, and the topic and the short description of your contribution. To suggest a perspective, it also receives your notes on other perspectives and the perspectives of your earlier stories. What you wrote under '{0}', your material, and your conversations never reach a story."), BflFormSection.WHAT_TOUCHES_ME.Title);

    /// <summary>
    /// Gets what the window says about what the search for a text sends to the web.
    /// </summary>
    private string SearchPrivacyText => this.SearchTopic.Length is 0
        ? TA("To find a published text, the lab sends only the perspective to a web search.")
        : string.Format(Culture, TA("To find a published text, the lab sends only the perspective and the topic of the event to a web search, the topic as '{0}'."), this.SearchTopic);

    /// <summary>
    /// Gets how many stories the person has read, for the title of the window.
    /// </summary>
    private string StoryCount => string.Format(Culture, T("Stories read: {0}"), this.Stories.Count);

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        this.Teller.StoriesChanged += this.OnStoriesChangedAsync;
        await base.OnInitializedAsync();
    }

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();

        // The person may change the tool settings or the provider meanwhile, so the window checks anew every time:
        this.availability = await this.Teller.CheckAvailabilityAsync(this.Provider);
        if (this.loadedProjectId == this.ProjectId)
            return;

        this.loadedProjectId = this.ProjectId;
        this.stories = null;
        await this.LoadAsync();
        this.expandedStoryId = this.Stories.FirstOrDefault()?.Id;
    }

    /// <inheritdoc />
    protected override void DisposeResources()
    {
        this.Teller.StoriesChanged -= this.OnStoriesChangedAsync;
        base.DisposeResources();
    }

    /// <summary>
    /// Takes the perspective the person types, so that the buttons know it before the person leaves the field.
    /// </summary>
    /// <param name="value">The perspective.</param>
    private void SetPerspective(string? value)
    {
        var entered = value ?? string.Empty;
        this.perspective = entered.Length > BflStory.MAX_PERSPECTIVE_CHARACTERS ? entered[..BflStory.MAX_PERSPECTIVE_CHARACTERS] : entered;
    }

    /// <summary>
    /// Stores the perspective in the field once the person leaves it, so that it is there when they come back.
    /// </summary>
    private async Task StorePerspectiveAsync()
    {
        if (this.stories is not { } loaded || string.Equals(loaded.PerspectiveDraft, this.perspective, StringComparison.Ordinal))
            return;

        loaded.PerspectiveDraft = this.perspective;
        try
        {
            await this.StoriesStored.InvokeAsync(await this.Store.SaveStoryPerspectiveAsync(this.ProjectId, this.perspective));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            this.Logger.LogError(exception, "The BeyondFacts Lab could not store the perspective of the preparation '{ProjectId}'.", this.ProjectId);
            await this.MessageBus.SendError(new(AppIcons.SAVE_FAILED, TA("AI Studio could not store the perspective. Please try again.")));
        }
    }

    /// <summary>
    /// Lets the lab suggest a perspective, and closes the stories meanwhile, so that the person sees the new perspective
    /// in the field instead of the story they just read.
    /// </summary>
    private void SuggestPerspective()
    {
        if (!this.CanAsk)
            return;

        this.expandedStoryId = null;
        this.Teller.StartPerspectiveSuggestion(this.ProjectId, this.Provider);
    }

    private async Task ReadStory()
    {
        if (!this.CanTell)
            return;

        // The story searches the web for literature unless the provider cannot, see BflStoryTeller.TellAsync:
        var perspectiveToTell = this.perspective;
        if (this.availability is not { CanResearch: false } && !await this.WebResearchConsent.AskAsync(this.DialogService, this.ProjectId))
            return;

        this.Teller.StartStory(this.ProjectId, this.Provider, perspectiveToTell);
    }

    private Task CancelAsync() => this.Teller.CancelAsync(this.ProjectId);

    /// <summary>
    /// Closes the window and lets the conversation go on without a story, about the perspective in the field if there
    /// is one.
    /// </summary>
    /// <remarks>
    /// The window closes right away, not once the answer is complete: the conversation scrolls the message to the top
    /// of the page, and a window closing above it later would move the answer while the person reads it. When the
    /// message does not go in, the window opens again.
    /// </remarks>
    private async Task ContinueWithoutStoryAsync()
    {
        var chosen = this.perspective.Trim();
        var message = chosen.Length is 0
            ? T("I would like to continue without a story.")
            : string.Format(Culture, T("I would like to think about the perspective '{0}' without a story."), chosen);

        this.isExpanded = false;
        if (!await this.SendAsync(message))
            this.isExpanded = true;
    }

    private void Skip() => this.isExpanded = false;

    /// <summary>
    /// Opens or closes the window. Opened while the field is empty, the window lets the lab suggest a perspective right
    /// away, so that the person has something to start from; once the field holds one, opening asks for nothing.
    /// </summary>
    /// <param name="expanded">Whether the window is open now.</param>
    private void SetWindowExpanded(bool expanded)
    {
        this.isExpanded = expanded;
        if (expanded && this.perspective.Trim().Length is 0)
            this.SuggestPerspective();
    }

    /// <summary>
    /// Lets the conversation of the step think about a story with the person.
    /// </summary>
    /// <param name="story">The story.</param>
    private Task ReflectAsync(BflStory story) => this.SendAsync(string.Format(Culture, T("I have read the story from the perspective '{0}' and would like to think about it."), story.Perspective));

    /// <summary>
    /// Sends a message of the person into the conversation of the step, and tells them when it could not.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>True when the conversation took the message.</returns>
    private async Task<bool> SendAsync(string message)
    {
        if (this.SendMessageAsync is not { } sendMessageAsync)
            return false;

        if (await sendMessageAsync(message))
            return true;

        await this.MessageBus.SendWarning(new(AppIcons.CHAT, TA("The message did not reach the conversation. Wait until the conversation has answered, and try again.")));
        return false;
    }

    /// <summary>
    /// Deletes a story once the person confirmed it.
    /// </summary>
    /// <param name="story">The story.</param>
    private async Task DeleteAsync(BflStory story)
    {
        var parameters = new DialogParameters<ConfirmDialog>
        {
            { dialog => dialog.Message, string.Format(Culture, TA("Delete the story from the perspective '{0}'? The lab cannot bring it back."), story.Perspective) },
        };

        var reference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Delete story"), parameters, DialogOptions.FULLSCREEN);
        var result = await reference.Result;
        if (result is null || result.Canceled)
            return;

        try
        {
            await this.StoriesStored.InvokeAsync(await this.Store.DeleteStoryAsync(this.ProjectId, story.Id));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            this.Logger.LogError(exception, "The BeyondFacts Lab could not delete a story of the preparation '{ProjectId}'.", this.ProjectId);
            await this.MessageBus.SendError(new(AppIcons.SAVE_FAILED, TA("AI Studio could not delete the story. Please try again.")));
        }

        await this.LoadAsync();
    }

    private void SetExpanded(BflStory story, bool expanded)
    {
        if (expanded)
            this.expandedStoryId = story.Id;
        else if (this.expandedStoryId == story.Id)
            this.expandedStoryId = null;
    }

    /// <summary>
    /// Gets the line in the title of a story: when the lab told it.
    /// </summary>
    /// <param name="story">The story.</param>
    private string ToldOn(BflStory story) => string.Format(Culture, T("Told on {0}"), story.CreatedAtUtc.ToLocalTime().ToString("g", Culture));

    /// <summary>
    /// Reads the stories again once the teller started, changed, or ended an activity, or stored a story or a
    /// perspective.
    /// </summary>
    /// <param name="projectId">The ID of the preparation whose stories changed.</param>
    private Task OnStoriesChangedAsync(Guid projectId)
    {
        if (projectId != this.ProjectId)
            return Task.CompletedTask;

        return this.InvokeAsync(async () =>
        {
            var newestBefore = this.Stories.FirstOrDefault()?.Id;
            await this.LoadAsync();

            // A new story opens:
            if (this.Stories.FirstOrDefault() is { } newest && newest.Id != newestBefore)
                this.expandedStoryId = newest.Id;

            // Once the activity ended, the page learns the new time of change of the preparation:
            if (this.Activity is null && await this.Store.LoadAsync(projectId) is { } project)
                await this.StoriesStored.InvokeAsync(project);

            this.StateHasChanged();
        });
    }

    /// <summary>
    /// Reads the stories of the preparation shown, and the perspective with them.
    /// </summary>
    private async Task LoadAsync()
    {
        var projectId = this.ProjectId;
        try
        {
            var loaded = await this.Store.LoadStoriesAsync(projectId);

            // The page may have shown another preparation meanwhile:
            if (projectId != this.ProjectId)
                return;

            this.stories = loaded;
            this.cannotOpen = false;
            this.perspective = loaded.PerspectiveDraft;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            this.Logger.LogError(exception, "The BeyondFacts Lab cannot open the stories of the preparation '{ProjectId}'.", projectId);
            if (projectId != this.ProjectId)
                return;

            this.stories = null;
            this.cannotOpen = true;
        }
    }
}