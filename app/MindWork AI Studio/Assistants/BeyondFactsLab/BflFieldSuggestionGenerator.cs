using AIStudio.Provider;
using AIStudio.Tools.AssistantSessions;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Lets the model look through the material of a preparation for values of the empty fields of a step, which the
/// person finds as suggestions below the form, e.g., while the model opens the conversation of the step.
/// </summary>
/// <remarks>
/// The model writes in a hidden chat of its own, without the conversation, but with the system prompt of the step, so
/// it reads the material, the details, and the guidelines as the conversation does. Like the work state, a singleton,
/// so that the work goes on while the person looks at another page, and no AI task: it runs with the provider and the
/// restrictions of the preparation. The model answers in Markdown sections, which BflMarkdownSections reads strictly;
/// a suggestion which does not fit its field is left out. The suggestions join those of the work state, see
/// BflWorkState.AddSuggestions, and none reaches the form before the person takes it over.
/// </remarks>
/// <param name="store">The store of the lab.</param>
/// <param name="conversations">The conversations of the lab, whose prompts and checks the suggestions share.</param>
/// <param name="sessionService">The registry of running assistant sessions.</param>
/// <param name="messageBus">The message bus, for errors and for the note that the material held nothing.</param>
/// <param name="logger">The logger.</param>
public sealed class BflFieldSuggestionGenerator(BeyondFactsLabStore store, BflConversationService conversations, AssistantSessionService sessionService, MessageBus messageBus, ILogger<BflFieldSuggestionGenerator> logger)
{
    private static string TA(string fallbackEN) => Tools.PluginSystem.I18N.I.TA(fallbackEN, typeof(BflFieldSuggestionGenerator).Namespace, nameof(BflFieldSuggestionGenerator));

    /// <summary>
    /// The steps whose material the model looks through right now.
    /// </summary>
    private readonly HashSet<BflStepThreadLocation> running = [];

    /// <summary>
    /// Guards the steps whose material the model looks through right now.
    /// </summary>
    private readonly Lock runningLock = new();

    /// <summary>
    /// Happens when the model starts or ends looking through the material, and when new suggestions are stored.
    /// </summary>
    /// <remarks>
    /// Called on the thread of the request. A page renders through InvokeAsync.
    /// </remarks>
    public event Func<BflStepThreadLocation, Task>? SuggestionsChanged;

    /// <summary>
    /// Tells whether the model looks through the material for a step right now.
    /// </summary>
    /// <param name="location">The step.</param>
    public bool IsRunning(BflStepThreadLocation location)
    {
        lock (this.runningLock)
            return this.running.Contains(location);
    }

    /// <summary>
    /// Tells whether a step has fields for which the lab looks through the material: one which suggests from the
    /// material, with an empty field which takes a suggestion.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="form">The form of the step.</param>
    public static bool HasFieldsToSuggest(BflStep step, BflStepFormData form) => step.SuggestsFromMaterial && BflMarkdownSections.SuggestableFields(step, form).Count > 0;

    /// <summary>
    /// Tells whether a preparation has material this version can open.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task<bool> HasMaterialAsync(Guid projectId, CancellationToken token = default) => (await store.ListMaterialsAsync(projectId, token)).Any(entry => entry.IsAvailable);

    /// <summary>
    /// Starts looking through the material for a step and returns right away, e.g., while the model opens the
    /// conversation of the step.
    /// </summary>
    /// <remarks>
    /// Without material or without an empty field, nothing happens and nobody hears about it. SuggestAsync reports
    /// what it expects to fail; anything else is logged, since it would otherwise vanish with the task.
    /// </remarks>
    /// <param name="location">The step.</param>
    /// <param name="provider">The provider of the preparation.</param>
    public void Start(BflStepThreadLocation location, AIStudio.Settings.Provider provider) => _ = this.RunInBackgroundAsync(location, provider);

    /// <summary>
    /// Lets the model look through the material for values of the empty fields of a step and stores what it found as
    /// suggestions, beside those already waiting.
    /// </summary>
    /// <remarks>
    /// What goes wrong is reported through the message bus; the method itself does not fail. A step which suggests
    /// nothing from the material, a preparation without material, and a form without an empty field end it quietly.
    /// </remarks>
    /// <param name="location">The step.</param>
    /// <param name="provider">The provider which looks through the material.</param>
    public async Task SuggestAsync(BflStepThreadLocation location, AIStudio.Settings.Provider provider)
    {
        if (!location.Step.SuggestsFromMaterial)
            return;

        lock (this.runningLock)
        {
            if (!this.running.Add(location))
                return;
        }

        var sessionKey = SessionKey(location);
        var sessionId = Guid.Empty;
        var status = AssistantSessionStatus.FAILED;
        try
        {
            var form = await store.LoadFormAsync(location.ProjectId, location.Step);
            if (!HasFieldsToSuggest(location.Step, form) || !await this.HasMaterialAsync(location.ProjectId))
                return;

            var conversation = await conversations.GetAsync(location);
            if (conversation.Thread is not { } thread || !await conversations.CheckProviderAsync(location, thread, provider))
                return;

            var requestMaterial = await conversations.ComposeRequestAsync(location, provider);
            var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.FIELD_SUGGESTIONS_PATH, conversations.PromptOverridesDirectory);
            var request = BflPromptComposer.ComposeFieldSuggestionRequest(template, location.Step, form);

            // A chat without the conversation, which the person never sees and the lab never stores; it keeps where the conversation may send data:
            var hidden = thread with { Blocks = [] };
            BflThreadFactory.PrepareForRequest(hidden, provider, requestMaterial.SystemPrompt);

            var cancellation = new CancellationTokenSource();
            sessionId = (await sessionService.TryBeginAsync(sessionKey, Tools.Components.BEYOND_FACTS_LAB_ASSISTANT.Name, cancellation, null, new(StringComparer.Ordinal))).SessionId;
            await this.NotifyAsync(location);

            var answer = await BflHiddenRequest.AskAsync(hidden, provider, request, requestMaterial.Images, requestMaterial.OrganizationRules, cancellation.Token);
            if (cancellation.IsCancellationRequested)
            {
                status = AssistantSessionStatus.CANCELED;
                return;
            }

            // Without any answer, the provider failed, which it reported itself:
            if (string.IsNullOrWhiteSpace(answer))
                return;

            var suggestions = BflMarkdownSections.ReadSuggestions(answer, location.Step, form);
            status = AssistantSessionStatus.COMPLETED;
            if (suggestions.Count is 0)
            {
                await messageBus.SendInfo(new(AppIcons.FIELD_SUGGESTION_FROM_MATERIAL, string.Format(TA("The lab found nothing in the material for the empty fields of your details in the step '{0}'."), location.Step.Title)));
                return;
            }

            var workState = await store.LoadWorkStateAsync(location.ProjectId, location.Step);
            workState.AddSuggestions(suggestions);
            await store.SaveWorkStateAsync(location.ProjectId, location.Step, workState);
        }
        catch (OperationCanceledException)
        {
            status = AssistantSessionStatus.CANCELED;
        }
        catch (BflPromptOverrideException exception)
        {
            logger.LogWarning(exception, "A prompt override of the BeyondFacts Lab has a placeholder which the lab does not fill.");
            await messageBus.SendError(new(AppIcons.ERROR, string.Format(TA("The file '{0}' in the test folder of the BeyondFacts Lab contains the placeholder '{1}', which the lab does not fill in this file. Please correct the file and try again."), exception.FileName, exception.Placeholder)));
        }
        catch (ProviderRequestException exception)
        {
            logger.LogError(exception, "The provider request for suggestions from the material of the BeyondFacts Lab failed. Status={StatusCode}, Reason='{ReasonPhrase}'.", exception.StatusCode, exception.ReasonPhrase);
            await messageBus.SendError(new(AppIcons.PROVIDER_ERROR, exception.UserMessage));
        }
        catch (FileNotFoundException)
        {
            // The person deleted the preparation meanwhile; nothing is left to store.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or FormatException)
        {
            logger.LogError(exception, "The BeyondFacts Lab could not suggest values from the material for '{Location}'.", location.Key);
            await messageBus.SendError(new(AppIcons.SAVE_FAILED, TA("AI Studio could not suggest values from the material. Please try again.")));
        }
        finally
        {
            lock (this.runningLock)
                this.running.Remove(location);

            if (sessionId != Guid.Empty)
            {
                await sessionService.CompleteAsync(sessionKey, sessionId, status, string.Empty, null, new(StringComparer.Ordinal));
                await sessionService.ClearAsync(sessionKey);
            }

            await this.NotifyAsync(location);
        }
    }

    /// <summary>
    /// Stops the model looking through the material for a step.
    /// </summary>
    /// <param name="location">The step.</param>
    public Task CancelAsync(BflStepThreadLocation location) => sessionService.CancelAsync(SessionKey(location));

    /// <summary>
    /// Looks through the material for a step while nobody waits for it, and logs what nobody expected to fail.
    /// </summary>
    /// <param name="location">The step.</param>
    /// <param name="provider">The provider of the preparation.</param>
    private async Task RunInBackgroundAsync(BflStepThreadLocation location, AIStudio.Settings.Provider provider)
    {
        try
        {
            await this.SuggestAsync(location, provider);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The suggestions from the material of the BeyondFacts Lab for '{Location}' failed unexpectedly.", location.Key);
        }
    }

    /// <summary>
    /// Tells every page which listens that the suggestions of a step changed.
    /// </summary>
    /// <param name="location">The step.</param>
    private async Task NotifyAsync(BflStepThreadLocation location)
    {
        if (this.SuggestionsChanged is not { } handlers)
            return;

        foreach (var handler in handlers.GetInvocationList().Cast<Func<BflStepThreadLocation, Task>>())
        {
            try
            {
                await handler(location);
            }
            catch (Exception exception)
            {
                // A page which went away meanwhile must not stop the work:
                logger.LogDebug(exception, "A page of the BeyondFacts Lab could not show a change of the suggestions.");
            }
        }
    }

    /// <summary>
    /// Gets the key under which looking through the material for a step registers in AssistantSessionService, beside
    /// the conversation and the work state of the step.
    /// </summary>
    /// <param name="location">The step.</param>
    private static AssistantSessionKey SessionKey(BflStepThreadLocation location) => new(Tools.Components.BEYOND_FACTS_LAB_ASSISTANT, $"{location.Key}/field-suggestions");
}