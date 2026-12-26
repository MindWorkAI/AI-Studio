using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Tells the stories of the window "Another reality" in the step "Values and perspectives" of the BeyondFacts Lab: it
/// suggests a perspective, searches the web for a published text from a perspective, and writes a fictional scene
/// when it finds no text whose source it can check.
/// </summary>
/// <remarks>
/// <para>
/// Each request runs in a hidden chat of its own, which the person never sees and the lab never stores. None of them
/// knows the material, the work states, the conversations, or anything the person confided, see BflPromptComposer.
/// The search for literature receives only the perspective and the public topic of the event, since it searches the
/// web. Its answer counts as literature only once BflStoryVerification checked its source; otherwise, the lab writes a
/// scene and the story keeps why.
/// </para>
/// <para>
/// Like the research, a singleton, so that a story goes on while the person looks at another page, and no AI task: it
/// runs with the provider and the restrictions of the preparation. A preparation has one activity at a time.
/// </para>
/// </remarks>
/// <param name="store">The store of the lab.</param>
/// <param name="conversations">The conversations of the lab, whose checks of a provider and prompt overrides the stories share.</param>
/// <param name="toolRegistry">The registry of the tools.</param>
/// <param name="settingsManager">The settings.</param>
/// <param name="sessionService">The registry of running assistant sessions.</param>
/// <param name="webResearchConsent">What the person allowed the search for literature beforehand, since nobody can confirm a call in a hidden chat.</param>
/// <param name="messageBus">The message bus, for errors.</param>
/// <param name="logger">The logger.</param>
public sealed class BflStoryTeller(BeyondFactsLabStore store, BflConversationService conversations, ToolRegistry toolRegistry, SettingsManager settingsManager, AssistantSessionService sessionService, BflWebResearchConsent webResearchConsent, MessageBus messageBus, ILogger<BflStoryTeller> logger)
{
    /// <summary>
    /// The request which lets the model suggest a perspective. German, like the prompts.
    /// </summary>
    public const string PERSPECTIVE_REQUEST = "Schlage jetzt eine Perspektive vor, wie es die Abschnitte „Rolle“ und „Regeln“ beschreiben, und antworte in der Form des Abschnitts „Form“.";

    /// <summary>
    /// The request which lets the model write a scene. German, like the prompts.
    /// </summary>
    public const string SCENE_REQUEST = "Schreibe jetzt die Szene, wie es die Abschnitte „Rolle“ und „Regeln“ beschreiben, und antworte in der Form des Abschnitts „Form“.";

    /// <summary>
    /// The request which lets the agent search for literature. German, like the prompts.
    /// </summary>
    public const string LITERATURE_REQUEST = "Suche jetzt einen Text, wie es die Abschnitte „Vorgehen“ und „Regeln“ beschreiben, und antworte in der Form des Abschnitts „Form“.";

    private static string TB(string fallbackEN) => Tools.PluginSystem.I18N.I.T(fallbackEN, typeof(BflStoryTeller).Namespace, nameof(BflStoryTeller));

    private static string TA(string fallbackEN) => Tools.PluginSystem.I18N.I.TA(fallbackEN, typeof(BflStoryTeller).Namespace, nameof(BflStoryTeller));

    /// <summary>
    /// What the window does right now, by the IDs of the preparations.
    /// </summary>
    private readonly Dictionary<Guid, BflStoryActivity> running = [];

    /// <summary>
    /// Guards what the window does right now.
    /// </summary>
    private readonly Lock runningLock = new();

    /// <summary>
    /// Happens when an activity starts, changes, or ends, and when a story or a perspective is stored.
    /// </summary>
    /// <remarks>
    /// Called on the thread of the request with the ID of the preparation. A page renders through InvokeAsync.
    /// </remarks>
    public event Func<Guid, Task>? StoriesChanged;

    /// <summary>
    /// Gets what the window of a preparation does right now.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <returns>The activity; null while the window does nothing.</returns>
    public BflStoryActivity? ActivityOf(Guid projectId)
    {
        lock (this.runningLock)
            return this.running.TryGetValue(projectId, out var activity) ? activity : null;
    }

    /// <summary>
    /// Checks whether the search for literature can search the web with a provider.
    /// </summary>
    /// <param name="provider">The provider of the preparation.</param>
    /// <returns>What keeps each tool of the search from being offered.</returns>
    public Task<BflResearchAvailability> CheckAvailabilityAsync(AIStudio.Settings.Provider provider) => BflResearchAvailability.CheckAsync(toolRegistry, provider);

    /// <summary>
    /// Starts suggesting a perspective and returns right away.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="provider">The provider of the preparation.</param>
    public void StartPerspectiveSuggestion(Guid projectId, AIStudio.Settings.Provider provider) => _ = this.RunInBackgroundAsync(projectId, () => this.SuggestPerspectiveAsync(projectId, provider));

    /// <summary>
    /// Starts telling a story from a perspective and returns right away.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="provider">The provider of the preparation.</param>
    /// <param name="perspective">The perspective the person chose.</param>
    public void StartStory(Guid projectId, AIStudio.Settings.Provider provider, string perspective) => _ = this.RunInBackgroundAsync(projectId, () => this.TellAsync(projectId, provider, perspective));

    /// <summary>
    /// Lets the model suggest a perspective which differs from the earlier ones, and stores it as the perspective of the
    /// window, where the person may change it.
    /// </summary>
    /// <remarks>
    /// The request has no tools, so nothing goes to the web. What goes wrong is reported through the message bus; the
    /// method itself does not fail.
    /// </remarks>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="provider">The provider of the preparation.</param>
    public Task SuggestPerspectiveAsync(Guid projectId, AIStudio.Settings.Provider provider) => this.RunAsync(projectId, provider, BflStoryActivity.SUGGESTING_PERSPECTIVE, async token =>
    {
        var forms = await store.LoadFormsAsync(projectId, token);
        var stories = await store.LoadStoriesAsync(projectId, token);
        var language = (await settingsManager.GetActiveLanguagePlugin()).LangName;
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.PERSPECTIVE_PATH, conversations.PromptOverridesDirectory, token);

        var hidden = BflThreadFactory.CreateHidden("stories-perspective");
        BflThreadFactory.PrepareForRequest(hidden, provider, BflPromptComposer.ComposePerspectiveSuggestion(template, forms, stories, language));

        // Neither the material nor the guidelines of the organization:
        var answer = await BflHiddenRequest.AskAsync(hidden, provider, PERSPECTIVE_REQUEST, [], string.Empty, token);
        if (token.IsCancellationRequested)
            return AssistantSessionStatus.CANCELED;

        // Without any answer, the provider failed, which it reported itself:
        if (string.IsNullOrWhiteSpace(answer))
            return AssistantSessionStatus.FAILED;

        var perspective = BflStoryAnswer.ReadPerspective(answer);
        if (perspective.Length is 0)
        {
            logger.LogWarning("The model suggested no perspective the BeyondFacts Lab could read.");
            await messageBus.SendError(new(AppIcons.ERROR, TA("The lab could not suggest a perspective. Please try again, or enter one yourself.")));
            return AssistantSessionStatus.FAILED;
        }

        await store.SaveStoryPerspectiveAsync(projectId, perspective, token);
        return AssistantSessionStatus.COMPLETED;
    });

    /// <summary>
    /// Tells a story from a perspective and stores it: the summary of a published text whose source the lab checked,
    /// or else a fictional scene.
    /// </summary>
    /// <remarks>
    /// The lab searches for literature only while the provider can search the web; the scene needs no web. A
    /// perspective which is empty or too long tells nothing, since the window allows neither. What goes wrong is
    /// reported through the message bus; the method itself does not fail.
    /// </remarks>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="provider">The provider of the preparation.</param>
    /// <param name="perspective">The perspective the person chose.</param>
    public async Task TellAsync(Guid projectId, AIStudio.Settings.Provider provider, string perspective)
    {
        var chosen = perspective.Trim().ReplaceLineEndings(" ");
        if (chosen.Length is 0 or > BflStory.MAX_PERSPECTIVE_CHARACTERS)
        {
            logger.LogWarning("The BeyondFacts Lab got a perspective of {Length} characters, which it does not tell a story from.", chosen.Length);
            return;
        }

        var availability = await this.CheckAvailabilityAsync(provider);
        await this.RunAsync(projectId, provider, availability.CanResearch ? BflStoryActivity.SEARCHING_LITERATURE : BflStoryActivity.WRITING_SCENE, async token =>
        {
            await store.SaveStoryPerspectiveAsync(projectId, chosen, token);
            var forms = await store.LoadFormsAsync(projectId, token);
            var language = (await settingsManager.GetActiveLanguagePlugin()).LangName;

            BflLiteratureSearch? search = null;
            if (availability.CanResearch)
            {
                search = await this.SearchLiteratureAsync(projectId, chosen, forms, provider, language, token);
                if (token.IsCancellationRequested)
                    return AssistantSessionStatus.CANCELED;

                // The provider failed, which it reported itself:
                if (search is null)
                    return AssistantSessionStatus.FAILED;
            }

            var scene = string.Empty;
            if (search?.Literature is null)
            {
                await this.ChangeActivityAsync(projectId, BflStoryActivity.WRITING_SCENE);
                scene = await this.WriteSceneAsync(chosen, forms, provider, language, token);
                if (token.IsCancellationRequested)
                    return AssistantSessionStatus.CANCELED;

                if (scene.Length is 0)
                    return AssistantSessionStatus.FAILED;
            }

            await store.AddStoryAsync(projectId, StoryOf(chosen, search, scene, DateTimeOffset.UtcNow), token);
            return AssistantSessionStatus.COMPLETED;
        });
    }

    /// <summary>
    /// Puts a story together from what the search found and the scene the lab wrote.
    /// </summary>
    /// <remarks>
    /// The story keeps what left AI Studio for its search, also when the lab wrote a scene in place of the text.
    /// </remarks>
    /// <param name="perspective">The perspective the person chose.</param>
    /// <param name="search">What the search for literature did and found; null when the lab did not search.</param>
    /// <param name="scene">The scene; only used when the search found no text whose source the lab checked.</param>
    /// <param name="createdAtUtc">When the lab told the story.</param>
    /// <returns>The story.</returns>
    public static BflStory StoryOf(string perspective, BflLiteratureSearch? search, string scene, DateTimeOffset createdAtUtc)
    {
        var story = new BflStory
        {
            Id = Guid.NewGuid(),
            Perspective = perspective,
            SearchedEventTopic = search?.EventTopic ?? string.Empty,
            SearchQueries = [.. search?.SearchQueries ?? []],
            Pages = [.. search?.Pages ?? []],
            CreatedAtUtc = createdAtUtc
        };

        if (search?.Literature is { } literature)
        {
            story.Kind = BflStoryKind.LITERATURE;
            story.Text = literature.Story;
            story.Author = literature.Author;
            story.Work = literature.Work;
            story.Url = literature.Url;
            story.Quote = literature.Quote;
            story.SearchOutcome = BflStorySearchOutcome.VERIFIED_SOURCE;
            return story;
        }

        story.Kind = BflStoryKind.FICTIONAL_SCENE;
        story.Text = scene;
        story.SearchOutcome = search is null ? BflStorySearchOutcome.NOT_SEARCHED : BflStorySearchOutcome.NO_VERIFIED_SOURCE;
        return story;
    }

    /// <summary>
    /// Lets an agent search the web for a published text from a perspective, and checks the source of what it found.
    /// </summary>
    /// <param name="projectId">The ID of the preparation, whose consent to the web search counts, see BflWebResearchConsent.</param>
    /// <param name="perspective">The perspective.</param>
    /// <param name="forms">The forms of the preparation, of which the search receives the public topic of the event only.</param>
    /// <param name="provider">The provider of the preparation.</param>
    /// <param name="language">The name of the language the agent writes in.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What the search did and found; null when the provider failed.</returns>
    private async Task<BflLiteratureSearch?> SearchLiteratureAsync(Guid projectId, string perspective, IReadOnlyDictionary<BflStep, BflStepFormData> forms, AIStudio.Settings.Provider provider, string language, CancellationToken token)
    {
        var eventTopic = BflPromptComposer.StorySearchTopicOf(forms);
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.LITERATURE_PATH, conversations.PromptOverridesDirectory, token);

        var hidden = BflThreadFactory.CreateHidden("stories-literature");
        BflThreadFactory.PrepareForRequest(hidden, provider, BflPromptComposer.ComposeLiterature(template, perspective, eventTopic, language), BflResearchRunner.TOOL_IDS, webResearchConsent.ApprovedCollectionIdsOf(projectId));

        // Neither the material nor the guidelines of the organization: the search learns the perspective and the public topic only.
        var answer = await BflHiddenRequest.AskForAnswerAsync(hidden, provider, LITERATURE_REQUEST, [], string.Empty, token);
        if (!answer.EndedWithoutAnswer && string.IsNullOrWhiteSpace(answer.Text) && !token.IsCancellationRequested)
            return null;

        var trace = BflResearch.Of(string.Empty, answer.ToolInvocations, answer.Sources, [], DateTimeOffset.UtcNow);

        // An answer which ended early may lack a part of what it found, so the lab writes a scene, as when the search finds nothing:
        var found = answer.EndedWithoutAnswer || answer.EarlyEnd is not null ? null : BflStoryAnswer.ReadLiterature(answer.Text);
        var verified = found is null ? null : BflStoryVerification.Verify(found, hidden.RuntimeWebAddressesFromTools, answer.ToolInvocations);
        if (found is not null && verified is null)
            logger.LogInformation("The BeyondFacts Lab could not check the source the search for literature found, so it writes a scene.");

        return new BflLiteratureSearch(eventTopic, trace.SearchQueries, trace.Pages, verified);
    }

    /// <summary>
    /// Lets the model write a fictional scene from a perspective.
    /// </summary>
    /// <param name="perspective">The perspective.</param>
    /// <param name="forms">The forms of the preparation, of which the scene receives the topics and the short description of the appearance only.</param>
    /// <param name="provider">The provider of the preparation.</param>
    /// <param name="language">The name of the language the model writes in.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The scene; empty when the provider failed or the model declined, which the person then learned.</returns>
    private async Task<string> WriteSceneAsync(string perspective, IReadOnlyDictionary<BflStep, BflStepFormData> forms, AIStudio.Settings.Provider provider, string language, CancellationToken token)
    {
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.SCENE_PATH, conversations.PromptOverridesDirectory, token);
        var hidden = BflThreadFactory.CreateHidden("stories-scene");
        BflThreadFactory.PrepareForRequest(hidden, provider, BflPromptComposer.ComposeScene(template, forms, perspective, language));

        // Neither the material nor the guidelines of the organization:
        var answer = await BflHiddenRequest.AskAsync(hidden, provider, SCENE_REQUEST, [], string.Empty, token);
        if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(answer))
            return string.Empty;

        var scene = BflStoryAnswer.ReadScene(answer);
        if (scene.Length is 0)
        {
            logger.LogInformation("The model declined to write a scene for the BeyondFacts Lab.");
            await messageBus.SendError(new(AppIcons.ERROR, string.Format(TA("The lab cannot write a scene from the perspective '{0}'. Please choose another perspective."), perspective)));
        }

        return scene;
    }

    /// <summary>
    /// Runs an activity of the window of a preparation, unless the window does something already.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="provider">The provider of the preparation.</param>
    /// <param name="activity">The activity it starts with.</param>
    /// <param name="work">The work, which tells how it ended.</param>
    private async Task RunAsync(Guid projectId, AIStudio.Settings.Provider provider, BflStoryActivity activity, Func<CancellationToken, Task<AssistantSessionStatus>> work)
    {
        if (!await conversations.CheckProviderAsync(new BflStepThreadLocation(projectId, BflStep.VALUES_AND_PERSPECTIVES), BflThreadFactory.CreateHidden("stories"), provider))
            return;

        lock (this.runningLock)
        {
            if (!this.running.TryAdd(projectId, activity))
                return;
        }

        var sessionKey = SessionKey(projectId);
        var sessionId = Guid.Empty;
        var status = AssistantSessionStatus.FAILED;
        try
        {
            var cancellation = new CancellationTokenSource();
            sessionId = (await sessionService.TryBeginAsync(sessionKey, Tools.Components.BEYOND_FACTS_LAB_ASSISTANT.Name, cancellation, null, new(StringComparer.Ordinal))).SessionId;
            await this.NotifyAsync(projectId);
            status = await work(cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            status = AssistantSessionStatus.CANCELED;
        }
        catch (Exception exception) when (exception is BflPromptOverrideException or ProviderRequestException or IOException or UnauthorizedAccessException or InvalidDataException or FormatException)
        {
            await this.ReportFailureAsync(exception, projectId);
        }
        finally
        {
            lock (this.runningLock)
                this.running.Remove(projectId);

            if (sessionId != Guid.Empty)
            {
                await sessionService.CompleteAsync(sessionKey, sessionId, status, string.Empty, null, new(StringComparer.Ordinal));
                await sessionService.ClearAsync(sessionKey);
            }

            await this.NotifyAsync(projectId);
        }
    }

    /// <summary>
    /// Tells the person why the window could not finish, see RunAsync.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="projectId">The ID of the preparation, for the log.</param>
    private async Task ReportFailureAsync(Exception exception, Guid projectId)
    {
        switch (exception)
        {
            case BflPromptOverrideException overrideException:
                logger.LogWarning(overrideException, "A prompt override of the BeyondFacts Lab has a placeholder which the lab does not fill.");
                await messageBus.SendError(new(AppIcons.ERROR, string.Format(TA("The file '{0}' in the test folder of the BeyondFacts Lab contains the placeholder '{1}', which the lab does not fill in this file. Please correct the file and try again."), overrideException.FileName, overrideException.Placeholder)));
                break;

            case ProviderRequestException requestException:
                logger.LogError(requestException, "The provider request for a story of the BeyondFacts Lab failed. Status={StatusCode}, Reason='{ReasonPhrase}'.", requestException.StatusCode, requestException.ReasonPhrase);
                await messageBus.SendError(new(AppIcons.PROVIDER_ERROR, requestException.UserMessage));
                break;

            case FileNotFoundException:
                // The person deleted the preparation meanwhile; nothing is left to store.
                break;

            case InvalidDataException:
                logger.LogError(exception, "The BeyondFacts Lab cannot open the stories of the preparation '{ProjectId}'.", projectId);
                await messageBus.SendError(new(AppIcons.SAVE_FAILED, TB("This version of AI Studio cannot open the stories of this preparation. They stay as they are.")));
                break;

            default:
                logger.LogError(exception, "The BeyondFacts Lab could not tell a story for the preparation '{ProjectId}'.", projectId);
                await messageBus.SendError(new(AppIcons.SAVE_FAILED, TA("AI Studio could not finish the story or the perspective. Please try again.")));
                break;
        }
    }

    /// <summary>
    /// Stops what the window of a preparation does.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    public Task CancelAsync(Guid projectId) => sessionService.CancelAsync(SessionKey(projectId));

    /// <summary>
    /// Runs an activity while nobody waits for it, and logs what nobody expected to fail.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="work">The activity, which reports the failures it expects itself.</param>
    private async Task RunInBackgroundAsync(Guid projectId, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "A story of the preparation '{ProjectId}' of the BeyondFacts Lab failed unexpectedly.", projectId);
        }
    }

    /// <summary>
    /// Moves the window of a preparation on to its next activity, and tells every page.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="activity">The next activity.</param>
    private async Task ChangeActivityAsync(Guid projectId, BflStoryActivity activity)
    {
        lock (this.runningLock)
        {
            if (this.running.ContainsKey(projectId))
                this.running[projectId] = activity;
        }

        await this.NotifyAsync(projectId);
    }

    /// <summary>
    /// Tells every page which listens that the stories of a preparation, or what its window does, changed.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    private async Task NotifyAsync(Guid projectId)
    {
        if (this.StoriesChanged is not { } handlers)
            return;

        foreach (var handler in handlers.GetInvocationList().Cast<Func<Guid, Task>>())
        {
            try
            {
                await handler(projectId);
            }
            catch (Exception exception)
            {
                // A page which went away meanwhile must not stop the work:
                logger.LogDebug(exception, "A page of the BeyondFacts Lab could not show a change of the stories.");
            }
        }
    }

    /// <summary>
    /// Gets the key under which the window of a preparation registers in AssistantSessionService, beside the
    /// conversations and the research.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    private static AssistantSessionKey SessionKey(Guid projectId) => new(Tools.Components.BEYOND_FACTS_LAB_ASSISTANT, $"{projectId:D}/stories");
}