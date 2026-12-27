using AIStudio.Chat;
using AIStudio.Chat.Compression;
using AIStudio.Dialogs;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Dialogs.Settings;
using AIStudio.Tools.AIJobs;
using AIStudio.Tools.AssistantLaunch;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Imports;
using AIStudio.Tools.Media;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Web;

using Microsoft.AspNetCore.Components;

using MudBlazor.Utilities;

using Timer = System.Timers.Timer;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Assistants;

public abstract partial class AssistantBase<TSettings> : AssistantLowerBase where TSettings : IComponent
{
    [Inject]
    private IDialogService DialogService { get; init; } = null!;
    
    [Inject]
    protected IJSRuntime JsRuntime { get; init; } = null!;

    [Inject]
    protected RustService RustService { get; init; } = null!;

    [Inject]
    protected AIGeneratedContentDisclosureService DisclosureService { get; init; } = null!;

    [Inject]
    protected ToolRegistry ToolRegistry { get; init; } = null!;

    [Inject]
    private ToolRunConsentService ToolRunConsentService { get; init; } = null!;

    [Inject]
    protected NavigationManager NavigationManager { get; init; } = null!;
    
    [Inject]
    protected ILogger<AssistantBase<TSettings>> Logger { get; init; } = null!;
    
    [Inject]
    private MudTheme ColorTheme { get; init; } = null!;

    [Inject]
    protected AssistantSessionService AssistantSessionService { get; init; } = null!;

    [Inject]
    private AssistantLaunchService AssistantLaunchService { get; init; } = null!;

    [Inject]
    private ConversationTokenCounter TokenCounter { get; init; } = null!;

    [Inject]
    protected AttachedImageService AttachedImageService { get; init; } = null!;

    /// <summary>
    /// Gets the job service used to run assistant-created chats independently from the assistant UI.
    /// </summary>
    [Inject]
    protected AIJobService AIJobService { get; init; } = null!;

    [Inject]
    protected MediaTranscriptionService MediaTranscriptionService { get; init; } = null!;

    /// <summary>
    /// Loads web content for the web content readers of this assistant, also while the user is elsewhere.
    /// </summary>
    [Inject]
    private WebContentImportService WebContentImportService { get; init; } = null!;

    protected abstract string Title { get; }
    
    protected abstract string Description { get; }
    
    protected abstract string SystemPrompt { get; }

    protected abstract Tools.Components Component { get; }

    /// <summary>
    /// The name of the assistant plugin, which is only set by plugin-provided assistants.
    /// </summary>
    protected virtual string RuntimeAssistantName => string.Empty;
    
    protected virtual Func<string> Result2Copy => () => this.ResultingContentBlock is null ? string.Empty : this.ResultingContentBlock.Content switch
    {
        ContentText textBlock => textBlock.Text,
        _ => string.Empty,
    };

    /// <summary>
    /// What an export of the result is named after, which the save dialog suggests as file name.
    /// An assistant whose result is about something more specific than the assistant itself names that.
    /// </summary>
    protected virtual string ExportFileName => this.Title;

    protected abstract void ResetForm();

    protected abstract bool MightPreselectValues();
    
    protected abstract string SubmitText { get; }
    
    protected abstract Func<Task> SubmitAction { get; }
    
    protected virtual bool SubmitDisabled => false;

    /// <summary>
    /// Whether the assistant shows its submit button at all.
    /// </summary>
    /// <remarks>
    /// An assistant which first asks what to work on, e.g., a document or a text, hides the button
    /// until the user chose, since there is nothing to submit before.
    /// </remarks>
    protected virtual bool ShowSubmit => true;

    private protected virtual RenderFragment? Body => null;

    private protected virtual RenderFragment? AfterSubmitContent => null;

    private protected virtual RenderFragment? BelowSubmitContent => null;

    protected virtual bool ShowResult => true;
    
    protected virtual bool ShowEntireChatThread => false;

    protected virtual bool AllowProfiles => true;

    protected virtual bool ShowProfileSelection => true;
    
    protected virtual bool ShowDedicatedProgress => false;

    /// <summary>
    /// What the assistant is doing right now, shown below the dedicated progress bar; empty for no text.
    /// </summary>
    protected virtual string ProgressText => string.Empty;
    
    protected virtual bool ShowSendTo => true;
    
    protected virtual bool ShowCopyResult => true;

    /// <summary>
    /// Whether "Copy result", and copying or exporting the answers this assistant shows, end them with the
    /// notice that AI generated them, when that is switched on.
    /// </summary>
    /// <remarks>
    /// An assistant whose result is meant for a program or another model rather than for a reader turns
    /// this off, because one sentence more would change what the result does.
    /// </remarks>
    protected virtual bool AddsAIGeneratedContentDisclosure => true;

    protected virtual bool ShowReset => true;

    /// <summary>
    /// Whether the footer shows the confidence card of the selected provider, and the submit button its confidence,
    /// when the user wants to see confidences, see DataConfidence.ShowProviderConfidence.
    /// </summary>
    /// <remarks>
    /// An assistant which works with several providers at once turns this off: the footer would show only one of them.
    /// It shows the confidence next to each provider selection instead, see ProviderSelectionWithConfidence.
    /// </remarks>
    protected virtual bool ShowProviderConfidence => true;

    /// <summary>
    /// The minimum confidence of a provider which may see what this assistant holds.
    /// </summary>
    /// <remarks>
    /// The one of its component, see SettingsManager.GetMinimumConfidenceLevel. An assistant whose selection of providers
    /// demands more, e.g., the minimum of a policy, says so here, so that an export of its result demands the same.
    /// </remarks>
    protected virtual ConfidenceLevel MinimumConfidenceOfProviders => this.SettingsManager.GetMinimumConfidenceLevel(this.Component);

    /// <summary>
    /// Whether the system prompt starts with the current date and time.
    /// </summary>
    /// <remarks>
    /// Off for most assistants, whose results do not depend on the date. An assistant which writes
    /// the date into its result, or plans around it, turns this on rather than guessing the date.
    /// </remarks>
    protected virtual bool IncludeDateTime => false;

    protected virtual string? SendToChatVisibleUserPromptPrefix => null;

    protected virtual string? SendToChatVisibleUserPromptContent => null;

    protected virtual string? SendToChatVisibleUserPromptText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(this.SendToChatVisibleUserPromptPrefix))
                return null;

            if (string.IsNullOrWhiteSpace(this.SendToChatVisibleUserPromptContent))
                return this.SendToChatVisibleUserPromptPrefix;

            return $"""
                    {this.SendToChatVisibleUserPromptPrefix}
                    
                    {this.SendToChatVisibleUserPromptContent}
                    """;
        }
    }

    /// <summary>
    /// The thread with which a chat continues the conversation of this assistant.
    /// </summary>
    /// <remarks>
    /// It decides what the chat holds, not its system prompt: SendToAssistant sets that afterward from
    /// ChatSystemPrompt, whichever thread an assistant builds here.
    /// </remarks>
    protected virtual ChatThread ConvertToChatThread => this.CreateSendToChatThread();

    /// <summary>
    /// Which system prompt a chat gets which continues the conversation of this assistant: the default prompt
    /// of AI Studio, the prompt of this assistant, or a prompt this assistant writes for the chat.
    /// </summary>
    /// <remarks>
    /// There is no default on purpose, so that every assistant decides this itself. Its own prompt may
    /// forbid follow-up questions or demand JSON, and the default prompt of AI Studio knows nothing about its
    /// role and its settings. An assistant which starts no chat from its conversation chooses the default
    /// prompt of AI Studio.
    /// </remarks>
    protected abstract ChatSystemPromptChoice ChatSystemPrompt { get; }

    /// <summary>
    /// Takes over a text which another assistant or a chat sent to this assistant.
    /// </summary>
    /// <remarks>
    /// Every assistant which content may be sent to puts the text into its main field, see
    /// ComponentsExtensions.AllowSendTo. It comes before the preselected values, so a field which those only fill
    /// when empty keeps the text. An assistant which allows sending to it but takes nothing would leave the text
    /// lost without a word, which is why a test checks that each one overrides this.
    /// </remarks>
    /// <param name="payload">The text sent.</param>
    protected virtual void ApplyTextLaunchPayload(TextLaunchPayload payload) => this.Logger.LogError("The assistant '{Component}' allows sending text to it, but it does not take the text.", this.Component);

    /// <summary>
    /// What the text sent to this assistant demands, because of where it came from.
    /// </summary>
    /// <remarks>
    /// An answer written from mails demands here what it demanded in its chat. The thread of the
    /// assistant is created anew with every run, so the restrictions live here and go onto every thread
    /// this assistant runs, see AssignRuntimeIdentity, and onto every tool list, see GetRunnableToolIds.
    /// They stay until the form is reset, which removes the text as well.
    /// </remarks>
    private ChatRestrictions transferredRestrictions = ChatRestrictions.NONE;

    /// <summary>
    /// What the content of the form demands of a provider which sees it, for a run which has not started yet.
    /// </summary>
    protected ChatRestrictions RestrictionsOfForm => this.transferredRestrictions;

    /// <summary>
    /// The prompt this assistant wrote for a chat which continues its conversation, built when that
    /// conversation started; null when the assistant chose no prompt of its own or ran no conversation yet.
    /// </summary>
    /// <remarks>
    /// It follows the settings of the run, not the form as it is when the user sends the result on: the
    /// user may have changed the form since, e.g., the target language, without running the assistant
    /// again. The prompt of the assistant itself comes from its thread for the same reason, see
    /// WithChatSystemPrompt.
    /// </remarks>
    private string? customChatSystemPromptOfRun;

    /// <summary>
    /// What everything this assistant holds demands: the text sent to it and what its current thread read.
    /// </summary>
    private ChatRestrictions CurrentRestrictions => this.ChatThread?.CaptureRestrictions().StricterOf(this.transferredRestrictions) ?? this.transferredRestrictions;

    /// <summary>
    /// Tells an export of the result where its content comes from: this assistant, with what it holds demands, also its
    /// minimum confidence, and its provider.
    /// </summary>
    protected DocumentExportSource ExportSourceOfResult() => DocumentExportSource.Of(this.Title, this.CurrentRestrictions, this.ProviderSettings.Id, this.MinimumConfidenceOfProviders);

    /// <summary>
    /// Keeps what the current result demands, before the assistant puts that result into its own input.
    /// </summary>
    /// <remarks>
    /// Call this before clearing the thread: the result was written from what this thread read, and the
    /// web addresses in it were written by a model. Both stay with the input until the form is reset.
    /// </remarks>
    /// <param name="resultText">The result which becomes the new input.</param>
    protected void TakeOverRestrictionsOfResult(string resultText) => this.transferredRestrictions = this.CurrentRestrictions.WithWebAddressesWrittenByModelIn(resultText);

    private protected virtual RenderFragment? HeaderActions => null;

    private protected virtual RenderFragment? AfterResultContent => null;

    protected virtual IReadOnlyList<IButtonData> FooterButtons => [];

    protected virtual bool HasSettingsPanel => typeof(TSettings) != typeof(NoSettingsPanel);
    
    protected HashSet<string> SelectedToolIds = [];

    private readonly Timer formChangeTimer = new(TimeSpan.FromSeconds(1.6));

    protected MudForm? Form;
    protected CancellationTokenSource? CancellationTokenSource;
    private bool isDisposed;

    /// <summary>
    /// Whether this instance counts as showing its assistant, see AssistantSessionService.SetShown.
    /// </summary>
    /// <remarks>
    /// Blazor may dispose the instance while OnInitializedAsync still awaits something. It then signs in
    /// no more, and it signs off only once it signed in: otherwise, the assistant would count as shown
    /// forever, and a confirmation which waits there would notify nobody.
    /// </remarks>
    private bool countsAsShown;
    private AssistantSessionKey assistantSessionKey;
    private ImportOwner CurrentImportOwner => ImportOwner.ForAssistant(this.assistantSessionKey);
    private Guid? assistantSessionId;

    /// <summary>
    /// Whether the user decided already in this run to send a request which nearly fills the context window, see
    /// ConfirmContextWindowAsync; reset whenever a run starts.
    /// </summary>
    private bool askedAboutContextWindow;

    /// <summary>
    /// When the running session started, which the time below the progress bar counts from; null while
    /// no session runs. It comes from the session, so an instance which returns to a running session
    /// goes on counting where the first one was.
    /// </summary>
    private DateTimeOffset? processingStartedAt;

    private AssistantSessionSnapshot? pendingRenderedAssistantSessionSnapshot;
    private AssistantSessionSnapshot? lastAttachedAssistantSessionSnapshot;

    /// <summary>
    /// What this assistant holds once its defaults are applied, before the user changed anything; null until
    /// then, e.g., for a hidden assistant which sends the user to the overview instead.
    /// </summary>
    /// <remarks>
    /// When the user leaves the assistant, it stores a draft only if its state differs from this one, see
    /// SaveDraftIfChanged. A reset makes the state after the reset the new one.
    /// </remarks>
    private Dictionary<string, IAssistantSessionSnapshotField>? stateWithDefaults;

    /// <summary>
    /// Whether this assistant holds a text sent to it, which it keeps in a draft even when the user changed nothing else.
    /// </summary>
    private bool holdsSentText;

    /// <summary>
    /// Gets whether the Blazor component instance has already been disposed.
    /// </summary>
    protected bool IsAssistantComponentDisposed => this.isDisposed;

    /// <summary>
    /// Gets whether this component has attached an assistant session snapshot.
    /// </summary>
    protected bool HasAssistantSession => this.assistantSessionId is not null;

    /// <summary>Gets whether this assistant currently owns active media work.</summary>
    protected bool IsMediaImportBusy => this.MediaTranscriptionService.IsBusy(this.CurrentImportOwner);

    /// <summary>
    /// Gets the assistant-specific identifier used to distinguish session slots.
    /// </summary>
    protected virtual string AssistantSessionInstanceId => this.GetType().FullName ?? this.Component.ToString();
    
    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        // A text sent here comes first, so that the preselected values below only fill what it left empty:
        if (AssistantLaunchService.TakeTextPayload(this.Component) is { } textLaunchPayload)
        {
            this.transferredRestrictions = textLaunchPayload.Restrictions;
            this.ApplyTextLaunchPayload(textLaunchPayload);
            this.holdsSentText = true;
        }

        this.MediaTranscriptionService.StateChanged += this.OnMediaImportStateChanged;
        await base.OnInitializedAsync();

        if (!this.SettingsManager.IsAssistantVisible(this.Component, assistantName: this.Title))
        {
            this.Logger.LogInformation("Assistant '{AssistantTitle}' is hidden. Redirecting to the assistants overview.", this.Title);
            this.NavigationManager.NavigateTo(Routes.ASSISTANTS);
            return;
        }
        
        this.formChangeTimer.AutoReset = false;
        //
        // Mind the missing async here: a timer hands its elapsed event to a thread pool thread, where an
        // async handler has nobody to hand its exception to. Such an exception is not merely unobserved,
        // it is unhandled, and it takes the app down with it. Observing the task keeps it contained.
        //
        this.formChangeTimer.Elapsed += (_, _) =>
        {
            this.formChangeTimer.Stop();
            this.InvokeAsync(this.OnFormChange).Observe($"{nameof(AssistantBase<>)}: handling a form change");
        };
        
        this.MightPreselectValues();
        this.ProviderSettings = this.SettingsManager.GetPreselectedProvider(this.Component);
        this.CurrentProfile = this.SettingsManager.GetPreselectedProfile(this.Component);
        this.CurrentChatTemplate = this.SettingsManager.GetPreselectedChatTemplate(this.Component);
        this.SelectedToolIds = this.ToolRegistry.GetDefaultToolIds(this.Component);
        await this.OnDefaultsAppliedAsync();
        this.assistantSessionKey = new(this.Component, this.AssistantSessionInstanceId);
        this.stateWithDefaults = this.CaptureAssistantSessionState();
        if (this.isDisposed)
            return;

        this.AssistantSessionService.SetShown(this.assistantSessionKey, true);
        this.countsAsShown = true;
        await this.AttachAssistantSessionIfAvailable();
        await this.ConsumeMediaOutcomeAsync();
    }

    protected override async Task OnParametersSetAsync()
    {
        // Configure the spellchecking for the user input:
        this.SettingsManager.InjectSpellchecking(USER_INPUT_ATTRIBUTES);
        
        await base.OnParametersSetAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Reset the validation when not editing and on the first render.
        // We don't want to show validation errors when the user opens the dialog.
        if(firstRender && this.Form is not null)
            await this.Form.ResetValidationAsync();

        if (this.pendingRenderedAssistantSessionSnapshot is { } snapshot)
        {
            this.pendingRenderedAssistantSessionSnapshot = null;
            await this.OnAssistantSessionRenderedAsync(snapshot);
        }
        
        await base.OnAfterRenderAsync(firstRender);
    }

    #endregion

    private string TB(string fallbackEN) => this.T(fallbackEN, typeof(AssistantBase<>).Namespace, nameof(AssistantBase<>));

    /// <summary>
    /// Gets a text of this base class which addresses the reader; the collector files it under AssistantBase, not
    /// under the assistant which derives from it.
    /// </summary>
    private new string TA(string fallbackEN) => this.TA(fallbackEN, typeof(AssistantBase<>).Namespace, nameof(AssistantBase<>));

    private bool ShowsProviderConfidence => this.ShowProviderConfidence && this.SettingsManager.ConfigurationData.Confidence.ShowProviderConfidence;

    private string SubmitButtonStyle => this.ShowsProviderConfidence ? this.ProviderSettings.UsedLLMProvider.GetConfidence(this.SettingsManager).StyleBorder(this.SettingsManager) : string.Empty;

    private IReadOnlyList<Tools.Components> VisibleSendToAssistants => this.AssistantLaunchService.GetDestinationsFor(this.Component);
    
    protected string? ValidatingProvider(AIStudio.Settings.Provider provider)
    {
        if(provider.UsedLLMProvider == LLMProviders.NONE)
            return this.TA("Please select a provider.");

        // A provider which nothing else rules out may still be kept from the text sent here, because of where it came from:
        if (!this.transferredRestrictions.IsLLMProviderAllowed(provider) && ChatRestrictions.NONE.IsLLMProviderAllowed(provider))
            return this.TA("This provider may not see the text sent to this assistant, because of where the text came from. Please select another provider.");

        return null;
    }

    private async Task Start()
    {
        //
        // A provider which may not see the text sent here would fail the run without a word, see
        // ContentText.CreateFromProviderAsync, so the user hears about it before the run starts:
        //
        await this.RefreshProviderSelectionFromConfigurationAsync();
        if (this.ProviderSettings == Settings.Provider.NONE || this.ValidatingProvider(this.ProviderSettings) is not null)
        {
            await this.ReportProviderIssueAsync();
            return;
        }

        if (this.MediaTranscriptionService.IsBusy(this.CurrentImportOwner))
            return;

        var activeSession = this.AssistantSessionService.TryGetSnapshot(this.assistantSessionKey);
        if (activeSession?.IsActive ?? false)
        {
            await this.AttachAssistantSession(activeSession, restoreClientOnlyContent: true);
            return;
        }

        this.CancellationTokenSource = new();
        this.IsProcessing = true;
        this.askedAboutContextWindow = false;
        var startedSession = await this.AssistantSessionService.TryBeginAsync(this.assistantSessionKey, this.Title, this.CancellationTokenSource, this.ChatThread, this.CaptureAssistantSessionState(), this);
        if (startedSession.IsActive is not true || startedSession.Key != this.assistantSessionKey)
        {
            this.CancellationTokenSource.Dispose();
            this.CancellationTokenSource = null;
            return;
        }

        this.assistantSessionId = startedSession.SessionId;
        this.processingStartedAt = startedSession.StartedAt;
        await this.RefreshAssistantUIAsync();

        var sessionStatus = AssistantSessionStatus.COMPLETED;
        var errorMessage = string.Empty;
        try
        {
            await this.SubmitAction();

            if (this.CancellationTokenSource?.IsCancellationRequested ?? false)
                sessionStatus = AssistantSessionStatus.CANCELED;
        }
        catch (OperationCanceledException)
        {
            sessionStatus = AssistantSessionStatus.CANCELED;
        }
        catch (ProviderRequestException e)
        {
            sessionStatus = AssistantSessionStatus.FAILED;
            errorMessage = e.UserMessage;
            this.Logger.LogError(e, "The provider request failed for assistant '{AssistantTitle}'. Status={StatusCode}, Reason='{ReasonPhrase}', Body='{ResponseBody}'", this.Title, e.StatusCode, e.ReasonPhrase, e.ResponseBody);
            await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, e.UserMessage));
        }
        catch (Exception e)
        {
            sessionStatus = AssistantSessionStatus.FAILED;
            errorMessage = e.Message;
            this.Logger.LogError(e, "The assistant session '{AssistantTitle}' failed.", this.Title);
            await MessageBus.INSTANCE.SendError(new(AppIcons.ANSWER_STREAM, string.Format(this.TB("The assistant failed. The message is: '{0}'"), e.Message)));
        }
        finally
        {
            this.IsProcessing = false;
            this.processingStartedAt = null;
            var sessionCancellationTokenSource = this.CancellationTokenSource;
            this.CancellationTokenSource = null;
            if (this.assistantSessionId is { } sessionId)
            {
                await this.AssistantSessionService.CompleteAsync(this.assistantSessionKey, sessionId, sessionStatus, errorMessage, this.ChatThread, this.CaptureAssistantSessionState(), this);
                if (!this.isDisposed)
                    _ = this.AssistantSessionService.TryTakeInactiveSnapshot(this.assistantSessionKey);
            }
            sessionCancellationTokenSource?.Dispose();
            await this.RefreshAssistantUIAsync();
        }

        // Once the run is over, so that what the assistant does next, e.g., asking where to save, is not part of it:
        if (!this.isDisposed)
            await this.OnRunFinishedAsync(sessionStatus);
    }

    /// <summary>
    /// Called after a run of this assistant ended, while the user still looks at the assistant.
    /// </summary>
    /// <remarks>
    /// An assistant whose result is a file offers to save it here. Nothing calls this when the user left the
    /// assistant during the run: a dialog would open over whatever they look at now.
    /// </remarks>
    /// <param name="status">How the run ended.</param>
    protected virtual Task OnRunFinishedAsync(AssistantSessionStatus status) => Task.CompletedTask;

    /// <summary>
    /// Tells the user that the assistant cannot start with the selected provider, together with whatever else is missing.
    /// </summary>
    /// <remarks>
    /// Either no provider is selected, or the selected one may not see the text sent to this assistant,
    /// see ValidatingProvider. Most assistants validate their form only in their submit action, which
    /// never runs without a usable provider. Validating here marks the provider selection and lists the
    /// other issues as well. The form does not report the issue when it holds no provider selection, as
    /// with an assistant plugin without one, or when its selection still shows the provider which the
    /// refresh at the start has just dropped. Then the issue is added on its own.
    /// </remarks>
    private async Task ReportProviderIssueAsync()
    {
        if (this.Form is not null)
            await this.Form.ValidateAsync();

        if (this.ValidatingProvider(this.ProviderSettings) is { } issue && !this.InputIssues.Contains(issue))
            this.AddInputIssue(issue);
    }

    private void TriggerFormChange(FormFieldChangedEventArgs _)
    {
        this.formChangeTimer.Stop();
        this.formChangeTimer.Start();
    }
    
    /// <summary>
    /// This method is called after any form field has changed.
    /// </summary>
    /// <remarks>
    /// This method is called after a delay of 1.6 seconds. This is to prevent
    /// the method from being called too often. This method is called after
    /// the user has stopped typing or selecting options.
    /// </remarks>
    protected virtual Task OnFormChange() => Task.CompletedTask;

    /// <summary>
    /// Allows assistants to finish asynchronous work after their configured defaults were applied.
    /// </summary>
    protected virtual Task OnDefaultsAppliedAsync() => Task.CompletedTask;
    
    /// <summary>
    /// Add an issue to the UI.
    /// </summary>
    /// <param name="issue">The issue to add.</param>
    protected void AddInputIssue(string issue)
    {
        Array.Resize(ref this.InputIssues, this.InputIssues.Length + 1);
        this.InputIssues[^1] = issue;
        this.InputIsValid = false;
        this.RefreshAssistantUIAsync().Observe($"{nameof(AssistantBase<>)}: rendering an added input issue");
    }
    
    /// <summary>
    /// Clear all input issues.
    /// </summary>
    protected void ClearInputIssues()
    {
        this.InputIssues = [];
        this.InputIsValid = true;
        this.RefreshAssistantUIAsync().Observe($"{nameof(AssistantBase<>)}: rendering cleared input issues");
    }

    protected void CreateChatThread()
    {
        this.ChatThread = new()
        {
            IncludeDateTime = this.IncludeDateTime,
            SelectedProvider = this.ProviderSettings.Id,
            SelectedProfile = this.AllowProfiles ? this.CurrentProfile.Id : Profile.NO_PROFILE.Id,
            SystemPrompt = this.SystemPrompt,
            WorkspaceId = Guid.Empty,
            ChatId = Guid.NewGuid(),
            Name = string.Format(this.TB("Assistant - {0}"), this.Title),
            Blocks = [],
        };

        this.AssignRuntimeIdentity(this.ChatThread);
        this.RememberCustomChatSystemPrompt();
    }

    protected Guid CreateChatThread(Guid workspaceId, string name)
    {
        var chatId = Guid.NewGuid();
        this.ChatThread = new()
        {
            IncludeDateTime = this.IncludeDateTime,
            SelectedProvider = this.ProviderSettings.Id,
            SelectedProfile = this.AllowProfiles ? this.CurrentProfile.Id : Profile.NO_PROFILE.Id,
            SystemPrompt = this.SystemPrompt,
            WorkspaceId = workspaceId,
            ChatId = chatId,
            Name = name,
            Blocks = [],
        };
        
        this.AssignRuntimeIdentity(this.ChatThread);
        this.RememberCustomChatSystemPrompt();
        return chatId;
    }

    /// <summary>
    /// Builds the prompt this assistant writes for a chat which continues its conversation, when it chose
    /// one, from the settings of the run which starts now.
    /// </summary>
    private void RememberCustomChatSystemPrompt() => this.customChatSystemPromptOfRun = this.ChatSystemPrompt is { Source: ChatSystemPromptSource.CUSTOM } choice ? choice.BuildCustomPrompt() : null;

    /// <summary>
    /// Sets who runs the given thread: this assistant's component and, for an assistant plugin, its name.
    /// It also puts the restrictions of a text sent to this assistant on the thread.
    /// </summary>
    /// <remarks>
    /// Both decide which tools the thread may use and what its requests to self-hosted servers name. Every
    /// way an assistant creates or sends a thread goes through here, so that none of them can forget one.
    /// That is why the restrictions of a text sent here go onto the thread here, too: every thread of this
    /// assistant may hold that text, its private threads for research included.
    /// </remarks>
    /// <param name="chatThread">The thread this assistant runs.</param>
    protected void AssignRuntimeIdentity(ChatThread chatThread)
    {
        chatThread.RuntimeComponent = this.Component;
        chatThread.RuntimeAssistantName = this.RuntimeAssistantName;
        chatThread.RequireRestrictions(this.transferredRestrictions);
    }

    private Task RefreshProviderSelectionFromConfigurationAsync()
    {
        this.ProviderSettings = this.SettingsManager.GetPreselectedProvider(this.Component, this.ProviderSettings.Id);
        return Task.CompletedTask;
    }

    protected virtual void ResetProviderAndProfileSelection()
    {
        this.ProviderSettings = this.SettingsManager.GetPreselectedProvider(this.Component);
        this.CurrentProfile = this.SettingsManager.GetPreselectedProfile(this.Component);
        this.CurrentChatTemplate = this.SettingsManager.GetPreselectedChatTemplate(this.Component);
        this.SelectedToolIds = this.ToolRegistry.GetDefaultToolIds(this.Component);
    }

    /// <summary>
    /// The tools this assistant runs with when its own rules name them, instead of asking the user.
    /// </summary>
    /// <remarks>
    /// Null is the normal case: the user picks the tools. An assistant whose configuration already
    /// says which tools belong to a run — a document analysis policy, for instance — returns them
    /// here. Its tool selection then disappears from the footer, because there is nothing left to
    /// choose: whoever wrote the policy has decided, and a user working with a policy rolled out by
    /// their organization gets it as configured.
    /// </remarks>
    protected virtual IReadOnlySet<string>? AssistantManagedToolIds => null;

    /// <summary>
    /// The tools this assistant may hand to a model with the provider it currently uses.
    /// </summary>
    /// <remarks>
    /// Whether the tools come from the assistant's own rules or from the user, the provider filter
    /// always has the last word: a tool asking for more confidence than the selected provider has
    /// never reaches the model, no matter who put it on the list. That filter belongs here rather
    /// than into the stored selection, because a provider with too little confidence must not cost
    /// the user a tool for good. The same goes for a tool which a mailbox the thread read from
    /// keeps back.
    /// </remarks>
    /// <param name="outboundDataRestriction">Where the thread the tools run in may still send data, see ChatThread.RequiredOutboundDataRestriction. A text sent to this assistant may demand more, and then that counts.</param>
    protected HashSet<string> GetRunnableToolIds(OutboundDataRestriction outboundDataRestriction)
    {
        // Every thread of this assistant may hold the text sent to it, so what that text demands holds whoever asks:
        outboundDataRestriction = outboundDataRestriction.StricterOf(this.transferredRestrictions.OutboundData.Restriction);

        if (this.AssistantManagedToolIds is not null)
            return this.ToolRegistry.FilterToolIdsForProvider(this.ProviderSettings, this.AssistantManagedToolIds, outboundDataRestriction);

        // What the user cannot see, the assistant does not use:
        if (!this.SettingsManager.IsToolSelectionVisible(this.Component))
            return [];

        return this.ToolRegistry.FilterToolIdsForProvider(this.ProviderSettings, this.SelectedToolIds, outboundDataRestriction);
    }

    /// <summary>
    /// Asks once, before requests which nobody sees, whether their tools which need confirmation may run.
    /// </summary>
    /// <remarks>
    /// A request out of sight, such as one document of a batch or the research of the SWOT analysis,
    /// cannot show a single tool call for confirmation, see ToolRunConsentService. The caller puts
    /// the allowed collections into ChatThread.ApprovedToolCollectionIds of each thread of the run.
    /// How to ask comes from the entry of the assistant in ToolRunConsentAssistants.
    /// </remarks>
    /// <param name="runnableToolIds">The tools the requests may use.</param>
    /// <returns>What the user decided, with the collections they allowed.</returns>
    protected Task<ToolRunConsent> AskForToolRunConsentAsync(IEnumerable<string> runnableToolIds) => this.ToolRunConsentService.AskAsync(this.DialogService, runnableToolIds, this.GetToolRunConsentOptions());

    /// <summary>
    /// How this assistant asks before it works in the background, taken from its entry in ToolRunConsentAssistants.
    /// </summary>
    /// <remarks>
    /// An assistant without an entry still asks, as one which runs without its tools, but the tool settings leave it
    /// out when they warn about switching off allowances beforehand.
    /// </remarks>
    private ToolRunConsentOptions GetToolRunConsentOptions()
    {
        if (ToolRunConsentAssistants.Find(this.Component) is { } assistant)
            return assistant.Options;

        this.Logger.LogWarning("The assistant '{Component}' asks whether its tools may run in the background, but it is missing from ToolRunConsentAssistants.", this.Component);
        return new();
    }

    /// <summary>
    /// The thread whose hidden answers asked about their tools, see ApproveToolsForHiddenAnswerAsync.
    /// </summary>
    private ChatThread? toolApprovalAskedThread;

    /// <summary>
    /// The collections asked about for that thread, whatever the user answered.
    /// </summary>
    private readonly HashSet<string> toolApprovalAskedCollectionIds = new(StringComparer.Ordinal);

    /// <summary>
    /// Asks before a hidden answer of the assistant's own thread whether its tools may run, once per thread and collection.
    /// </summary>
    /// <remarks>
    /// An assistant which hides its answers, such as the Slide Assistant, often asks again right
    /// away to repair an answer. Asking the user each time would not tell them anything new, so a
    /// collection once asked about counts as decided for the thread, also when the user declined.<br/><br/>
    /// The thread is the assistant's own, so what the user allows here holds for the rest of the
    /// assistant, like an allowance given while confirming a call in it.
    /// </remarks>
    private async Task ApproveToolsForHiddenAnswerAsync(ChatThread thread)
    {
        if (!ReferenceEquals(this.toolApprovalAskedThread, thread))
        {
            this.toolApprovalAskedThread = thread;
            this.toolApprovalAskedCollectionIds.Clear();
        }

        var decided = new HashSet<string>(this.toolApprovalAskedCollectionIds, StringComparer.Ordinal);
        decided.UnionWith(thread.ApprovedToolCollectionIds);

        // The request is on its way already, so the user may only allow the tools or go on without them:
        var asked = this.ToolRegistry.NormalizeSelection(thread.RuntimeSelectedToolIds);
        var consent = await this.ToolRunConsentService.AskAsync(this.DialogService, thread.RuntimeSelectedToolIds, this.GetToolRunConsentOptions() with { MayCancel = false }, decided);
        thread.ApprovedToolCollectionIds.UnionWith(consent.ApprovedCollectionIds);
        this.toolApprovalAskedCollectionIds.UnionWith(asked);
    }

    /// <summary>
    /// Takes over a changed tool selection, no matter where the user made it.
    /// </summary>
    /// <remarks>
    /// The footer offers one; an assistant may instead put the tools next to the setting they
    /// belong to, as the batch processing does with its instructions. Both end up here.
    /// </remarks>
    protected Task SelectedToolIdsChanged(HashSet<string> updatedToolIds)
    {
        this.SelectedToolIds = this.ToolRegistry.NormalizeSelection(updatedToolIds);
        return Task.CompletedTask;
    }
    
    /// <summary>
    /// Adds a request to the conversation of this assistant.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="hideContentFromUser">Whether the request is hidden from the user.</param>
    /// <param name="imageQuestion">What the task needs to know about the attached images, for the model which describes them, see ContentText.RuntimeImageQuestion. Empty for a general description.</param>
    /// <param name="attachments">The files which go along.</param>
    /// <returns>When the request was added.</returns>
    protected DateTimeOffset AddUserRequest(string request, bool hideContentFromUser = false, string imageQuestion = "", params List<FileAttachment> attachments)
    {
        var time = DateTimeOffset.Now;
        this.LastUserPrompt = new ContentText
        {
            Text = request,
            FileAttachments = attachments,
            RuntimeImageQuestion = imageQuestion.Trim(),
        };
        
        this.ChatThread!.Blocks.Add(new ContentBlock
        {
            Time = time,
            ContentType = ContentType.TEXT,
            HideFromUser = hideContentFromUser,
            Role = ChatRole.USER,
            Content = this.LastUserPrompt,
        });
        
        return time;
    }

    /// <summary>
    /// Asks the model for an answer to the conversation so far, and adds it as the result of this assistant.
    /// </summary>
    /// <param name="time">When the answer was asked for.</param>
    /// <param name="hideContentFromUser">Whether the answer is hidden from the user, e.g., because it is JSON; while
    /// it streams, only a changed progress text renders the form anew.</param>
    /// <param name="useSelectedTools">Whether the model may use the tools the user selected. False for a request
    /// which must rely on what the conversation holds already, e.g., one which reconciles results the tools
    /// gathered before.</param>
    /// <returns>The answer, or an empty string when the provider failed or the user kept the request from being
    /// sent, see ConfirmContextWindowAsync.</returns>
    protected async Task<string> AddAIResponseAsync(DateTimeOffset time, bool hideContentFromUser = false, bool useSelectedTools = true)
    {
        if (!await this.ConfirmContextWindowAsync(time))
            return string.Empty;

        var manageCancellationLocally = this.CancellationTokenSource is null;
        this.CancellationTokenSource ??= new CancellationTokenSource();
        
        var aiText = new ContentText
        {
            // We have to wait for the remote
            // for the content stream: 
            InitialRemoteWait = true,
        };

        //
        // The stream calls this for every chunk and waits for it. A checkpoint captures the whole
        // state of the assistant and makes the main layout render as well, so both happen only now
        // and then. When the stream is done, both happen in any case:
        //
        var lastRendering = DateTimeOffset.MinValue;
        var lastCheckpoint = DateTimeOffset.MinValue;
        string? lastProgressText = null;
        aiText.StreamingEvent = async () =>
        {
            var now = DateTimeOffset.Now;
            if (now - lastCheckpoint >= STREAMING_CHECKPOINT_MIN_TIME)
            {
                lastCheckpoint = now;
                await this.CheckpointAssistantSession();
            }

            if (now - lastRendering < STREAMING_RENDER_MIN_TIME)
                return;

            lastRendering = now;
            if (!hideContentFromUser)
            {
                await this.RefreshAssistantUIAsync();
                return;
            }

            //
            // A hidden answer shows nothing but the progress text, so the whole form renders only
            // when that text changed. Thinking models stream for minutes before they write a word:
            //
            await this.RefreshAssistantUIAsync(() =>
            {
                var progressText = this.ProgressText;
                if (progressText == lastProgressText)
                    return false;

                lastProgressText = progressText;
                return true;
            });
        };

        aiText.StreamingDone = async () =>
        {
            await this.CheckpointAssistantSession();
            await this.RefreshAssistantUIAsync();
        };

        this.ResultingContentBlock = new ContentBlock
        {
            Time = time,
            ContentType = ContentType.TEXT,
            Role = ChatRole.AI,
            Content = aiText,
            HideFromUser = hideContentFromUser,
        };

        if (this.ChatThread is not null)
        {
            this.ChatThread.Blocks.Add(this.ResultingContentBlock);
            this.ChatThread.SelectedProvider = this.ProviderSettings.Id;
            this.AssignRuntimeIdentity(this.ChatThread);
            this.ChatThread.SelectedToolIds = [..this.SelectedToolIds];
            this.ChatThread.RuntimeSelectedToolIds = useSelectedTools ? this.GetRunnableToolIds(this.ChatThread.RequiredOutboundDataRestriction.Restriction) : [];
            this.ChatThread.RuntimeToolsAreAssistantManaged = this.AssistantManagedToolIds is not null;

            // Only an answer the user sees can show a tool call which waits for confirmation:
            this.ChatThread.RuntimeAsksForToolApproval = !hideContentFromUser;
            if (hideContentFromUser && this.ChatThread.RuntimeSelectedToolIds.Count > 0)
                await this.ApproveToolsForHiddenAnswerAsync(this.ChatThread);
        }

        this.IsProcessing = true;
        await this.CheckpointAssistantSession();
        await this.RefreshAssistantUIAsync();
        
        try
        {
            // Use the selected provider to get the AI response.
            // By awaiting this line, we wait for the entire
            // content to be streamed.
            this.ChatThread = await aiText.CreateFromProviderAsync(this.ProviderSettings.CreateProvider(), this.ProviderSettings.Model, this.LastUserPrompt, this.ChatThread, this.CancellationTokenSource!.Token);

            // Return the AI response:
            return aiText.Text;
        }
        catch (ProviderRequestException e)
        {
            this.Logger.LogError(e, "The provider request failed for assistant '{AssistantTitle}'. Status={StatusCode}, Reason='{ReasonPhrase}', Body='{ResponseBody}'", this.Title, e.StatusCode, e.ReasonPhrase, e.ResponseBody);
            await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, e.UserMessage));

            if (this.ResultingContentBlock is not null && string.IsNullOrWhiteSpace(aiText.Text))
            {
                this.ChatThread?.Blocks.Remove(this.ResultingContentBlock);
                this.ResultingContentBlock = null;
            }

            return string.Empty;
        }
        finally
        {
            this.IsProcessing = this.assistantSessionId is not null && (this.AssistantSessionService.TryGetSnapshot(this.assistantSessionKey)?.IsActive ?? false);
            await this.CheckpointAssistantSession();
            await this.RefreshAssistantUIAsync();
        
            if(manageCancellationLocally)
            {
                this.CancellationTokenSource?.Dispose();
                this.CancellationTokenSource = null;
            }

            //
            // The handlers above close over this assistant, and the content stays in the chat
            // thread. The stream is over by now, so nothing has to listen to it anymore:
            //
            aiText.ResetStreamingHandlers();
        }
    }

    /// <summary>
    /// Asks the user what to do when the request about to be sent nearly fills the context window of the model, or no
    /// longer fits into it, e.g., because of its files.
    /// </summary>
    /// <remarks>
    /// Without it, the user hears only afterward that the request was too long, from the error of the provider, or not
    /// at all, when the provider leaves out a part of it. It asks from the share on from which the chat asks as well,
    /// see ConversationTokens.AsksBeforeSending, and only where the model states its window. The count takes the
    /// conversation of the assistant with its files and the system prompt it stores, but neither what the request adds
    /// to the system prompt nor the tools; it is an estimate, which rather asks too late than too early. A file which
    /// the counter has not read yet is read for it once, so the first request with a large file waits a little longer.
    /// <br/><br/>
    ///
    /// It asks at most once per run: a run with several requests which goes on after the user chose to send anyway
    /// would otherwise ask again with every request. When the user does not send, the request leaves the conversation,
    /// and the run stops as if the user had stopped it, so that no later request of the run goes out instead.
    /// <br/><br/>
    ///
    /// When the settings say to send without asking, the request goes out without the dialog. An assistant compresses
    /// nothing, so it asks when the settings say to compress, see ContextWindowFullHandling.Decide.
    /// <br/><br/>
    ///
    /// Requests which do not go through AddAIResponseAsync are not covered: the SWOT analysis, the stages of the
    /// Visual Briefing, the hidden requests of the BeyondFacts Lab, the batch processing, and the generation of
    /// assistant plugins send on their own. The chats of assistants decide for themselves, see
    /// EmbeddedChat.ShowsContextWindow.
    /// </remarks>
    /// <param name="time">When the request was added, see AddUserRequest.</param>
    /// <returns>True when the request is to be sent.</returns>
    private async Task<bool> ConfirmContextWindowAsync(DateTimeOffset time)
    {
        if (this.askedAboutContextWindow || this.ChatThread is not { } thread)
            return true;

        var imageCheck = this.AttachedImageService.Check(this.ProviderSettings, thread.CaptureRestrictions(), this.Component);
        var parts = ConversationParts.Of(thread, thread.SystemPrompt, string.Empty, null, imageCheck, null);
        var tokens = await this.TokenCounter.CountAsync(this.ProviderSettings, parts, thread.ReportedHistoryFor(this.ProviderSettings.Model), this.CancellationTokenSource?.Token ?? CancellationToken.None);
        var options = ChatCompressionOptions.Of(this.SettingsManager.ConfigurationData.ChatCompression);
        if (!tokens.AsksBeforeSending(options.ShareToAsk))
            return true;

        this.askedAboutContextWindow = true;
        if (ContextWindowFullHandling.Decide(options.WhenContextWindowFills, ChatCompressionOffer.NONE, canSendAnyway: true, mayCompressAutomatically: false) is ContextWindowFullAction.SEND)
            return true;

        if (await ContextWindowFullDialog.ShowAsync(this.DialogService, tokens, ContextWindowFullSubject.ASSISTANT_REQUEST, ChatCompressionOffer.NONE) is ContextWindowFullDecision.SEND_ANYWAY)
            return true;

        thread.Blocks.RemoveAll(block => block.Role is ChatRole.USER && block.Time == time);
        if (this.CancellationTokenSource is { } cancellation)
            await cancellation.CancelAsync();

        return false;
    }

    /// <summary>
    /// Starts the current assistant chat thread as a regular background-capable chat generation job.
    /// </summary>
    /// <remarks>
    /// Use this when an assistant creates a chat and hands it over to the chat page instead of
    /// rendering the answer inside the assistant UI.
    /// </remarks>
    /// <param name="time">The timestamp to use for the AI response block.</param>
    /// <param name="hideContentFromUser">Whether the AI response block should be hidden from the user.</param>
    /// <param name="isForeground">Whether the chat job should start as the current foreground job.</param>
    /// <returns>A task that completes after the chat job was registered.</returns>
    protected async Task StartChatGenerationJobAsync(DateTimeOffset time, bool hideContentFromUser = false, bool isForeground = true)
    {
        if (this.ChatThread is null)
            return;

        var aiText = new ContentText
        {
            InitialRemoteWait = true,
        };

        this.ResultingContentBlock = new ContentBlock
        {
            Time = time,
            ContentType = ContentType.TEXT,
            Role = ChatRole.AI,
            Content = aiText,
            HideFromUser = hideContentFromUser,
        };

        this.ChatThread.Blocks.Add(this.ResultingContentBlock);
        this.ChatThread.SelectedProvider = this.ProviderSettings.Id;
        this.AssignRuntimeIdentity(this.ChatThread);

        await this.CheckpointAssistantSession();
        await this.AIJobService.TryStartChatGenerationAsync(new ChatGenerationRequest
        {
            ChatThread = this.ChatThread,
            AIText = aiText,
            LastUserPrompt = this.LastUserPrompt,
            ProviderSettings = this.ProviderSettings,
            IsForeground = isForeground,
        });
    }
    
    private Task CancelStreaming() => this.CancelAssistantSessionAsync();

    /// <summary>
    /// Requests cancellation of the active assistant session.
    /// </summary>
    /// <remarks>
    /// Derived assistants should use this method instead of accessing their local
    /// cancellation token source. A component which reattaches after navigation
    /// does not own that source, while the session service still does.
    /// </remarks>
    /// <returns>A task that completes after cancellation was requested.</returns>
    protected Task CancelAssistantSessionAsync() => this.AssistantSessionService.CancelAsync(this.assistantSessionKey, this);
    
    protected async Task CopyToClipboard()
    {
        var result = this.Result2Copy();
        if (this.AddsAIGeneratedContentDisclosure)
            result = this.DisclosureService.AddDisclosureToMarkdown(result);

        await this.RustService.CopyText2Clipboard(result);
    }

    private ChatThread CreateSendToChatThread()
    {
        var originalChatThread = this.ChatThread ?? new ChatThread();
        if (string.IsNullOrWhiteSpace(this.SendToChatVisibleUserPromptText))
            return originalChatThread;

        var transferredBlocks = originalChatThread.Blocks
            .Select(block => block.Role is ChatRole.USER
                ? block.DeepClone(changeHideState: true)
                : block.DeepClone())
            .ToList();

        transferredBlocks.Insert(0, this.CreateSendToChatPrompt(originalChatThread.Blocks));
        return originalChatThread with
        {
            Blocks = transferredBlocks,
        };
    }

    /// <summary>
    /// Gives a chat which continues the conversation of this assistant the system prompt this assistant
    /// chose in ChatSystemPrompt, together with where it comes from.
    /// </summary>
    /// <remarks>
    /// The prompt of this assistant is the one its conversation ran with, and a prompt it wrote for the
    /// chat is the one built when that conversation started: the form may have changed since. Only a
    /// conversation restored without that prompt gets one built now. A prompt which turns out empty is a mistake of the assistant; the chat then gets the default prompt
    /// of AI Studio rather than none at all.
    /// </remarks>
    /// <param name="chatThread">The thread of the chat, which this assistant built in ConvertToChatThread.</param>
    /// <returns>A copy of the thread with the system prompt of the chat.</returns>
    private ChatThread WithChatSystemPrompt(ChatThread chatThread)
    {
        var choice = this.ChatSystemPrompt;
        var promptOfAssistant = this.ChatThread?.SystemPrompt is { } threadPrompt && !string.IsNullOrWhiteSpace(threadPrompt) ? threadPrompt : this.SystemPrompt;
        var prompt = choice.Source is ChatSystemPromptSource.CUSTOM && this.customChatSystemPromptOfRun is { } promptOfRun ? promptOfRun : choice.CreatePrompt(promptOfAssistant);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            this.Logger.LogError("The system prompt which the assistant '{Component}' chose for the chat ({Source}) is empty. The chat gets the default prompt of AI Studio instead.", this.Component, choice.Source);
            return chatThread with { SystemPrompt = SystemPrompts.DEFAULT, SystemPromptOrigin = null };
        }

        return chatThread with
        {
            SystemPrompt = prompt,
            SystemPromptOrigin = choice.Source is ChatSystemPromptSource.AI_STUDIO_DEFAULT ? null : new ChatSystemPromptOrigin
            {
                Source = choice.Source,
                AssistantName = this.Title,
            },
        };
    }

    /// <summary>
    /// Creates the visible message of the user which opens a chat started from this assistant.
    /// </summary>
    /// <param name="blocks">The blocks which follow the message in the chat; it comes right before the earliest of them.</param>
    /// <returns>The message, with SendToChatVisibleUserPromptText as its text.</returns>
    private protected ContentBlock CreateSendToChatPrompt(IReadOnlyCollection<ContentBlock> blocks)
    {
        var earliestBlock = blocks.MinBy(x => x.Time);
        var visiblePromptTime = earliestBlock is null
            ? DateTimeOffset.Now
            : earliestBlock.Time == DateTimeOffset.MinValue
                ? earliestBlock.Time
                : earliestBlock.Time.AddTicks(-1);

        return new ContentBlock
        {
            Time = visiblePromptTime,
            ContentType = ContentType.TEXT,
            HideFromUser = false,
            Role = ChatRole.USER,
            Content = new ContentText
            {
                Text = this.SendToChatVisibleUserPromptText ?? string.Empty,
            },
        };
    }
    
    private static string? GetButtonIcon(string icon)
    {
        if(string.IsNullOrWhiteSpace(icon))
            return null;
        
        return icon;
    }
    
    protected async Task OpenSettingsDialog()
    {
        if (!this.HasSettingsPanel)
            return;

        var dialogParameters = new DialogParameters();
        await this.DialogService.ShowAsync<TSettings>(null, dialogParameters, DialogOptions.FULLSCREEN);
    }
    
    protected async Task SendToAssistant(Tools.Components destination, SendToButton sendToButton)
    {
        if (!this.VisibleSendToAssistants.Contains(destination))
            return;
        
        var contentToSend = sendToButton == default ? string.Empty : sendToButton.UseResultingContentBlockData switch
        {
            false => sendToButton.GetText(),
            true => this.ResultingContentBlock?.Content switch
            {
                ContentText textBlock => textBlock.Text,
                _ => string.Empty,
            },
        };

        // The chat starts from the conversation of this assistant, unless it only takes the text for the next message:
        if (destination is Tools.Components.CHAT && !sendToButton.SendToChatAsInput)
        {
            //
            // A chat of its own, so it starts without the tools the user allowed for the rest of this assistant: a
            // set shared with the thread of the assistant would carry what the user allows in the chat back into
            // the assistant, and the other way round. The same holds for the tools the model loaded:
            //
            var convertedChatThread = this.WithChatSystemPrompt(this.ConvertToChatThread with
            {
                SelectedProvider = this.ProviderSettings.Id,
                ApprovedToolCollectionIds = new(StringComparer.Ordinal),
                ApprovedToolIds = new(StringComparer.Ordinal),
                LoadedToolIds = [],
            });

            //
            // The chat holds what this assistant held, whichever thread the assistant builds it from: some
            // assistants start it from a new thread, which has read nothing, or from none at all. The copy
            // above is the chat's own, so tightening it leaves the thread of this assistant as it is:
            //
            convertedChatThread.RequireRestrictions(this.CurrentRestrictions);

            // Some assistants start the chat under an id of its own, so what their answers received goes along. A chat without an id received nothing:
            if (this.ChatThread is { } assistantChat && convertedChatThread.ChatId != Guid.Empty && assistantChat.ChatId != convertedChatThread.ChatId)
                await ChatProvenance.CopyChatAsync(assistantChat.ChatId, convertedChatThread.ChatId);

            MessageBus.INSTANCE.DeferMessage(this, Event.SEND_TO_CHAT, new ChatStartRequest(convertedChatThread));
            this.NavigationManager.NavigateTo(Routes.CHAT);
            return;
        }

        // A model wrote what an assistant sends, even when it falls back to the input, so it gets filtered, and none of its addresses counts as given:
        var payload = await this.AssistantLaunchService.CreateTextPayloadAsync(contentToSend, writtenByModel: true, this.CurrentRestrictions, this.Title);
        await this.AssistantLaunchService.LaunchAsync(destination, payload);
    }

    private async Task InnerResetForm()
    {
        if ((this.AssistantSessionService.TryGetSnapshot(this.assistantSessionKey)?.IsActive ?? false)
            || this.MediaTranscriptionService.IsBusy(this.CurrentImportOwner)
            || this.WebContentImportService.IsBusy(this.CurrentImportOwner))
            return;

        await this.AssistantSessionService.ClearAsync(this.assistantSessionKey);
        this.MediaTranscriptionService.ClearOwnerState(this.CurrentImportOwner);
        this.WebContentImportService.ClearOwnerState(this.CurrentImportOwner);
        this.assistantSessionId = null;
        this.ClearConversationState();

        // The text sent here is gone with the form, and what it demanded goes with it:
        this.transferredRestrictions = ChatRestrictions.NONE;
        this.customChatSystemPromptOfRun = null;
        this.ProviderSettings = Settings.Provider.NONE;
        
        await this.JsRuntime.ClearDiv(BEFORE_RESULT_DIV_ID);
        await this.JsRuntime.ClearDiv(RESULT_DIV_ID);
        await this.JsRuntime.ClearDiv(AFTER_RESULT_DIV_ID);
        
        this.ResetForm();
        this.ResetProviderAndProfileSelection();
        await this.OnDefaultsAppliedAsync();
        
        this.InputIsValid = false;
        this.InputIssues = [];
        
        // The draft is gone with the reset, see ClearAsync above, and the form starts anew:
        this.stateWithDefaults = this.CaptureAssistantSessionState();
        this.holdsSentText = false;

        if (this.Form is not null)
            await this.Form.ResetValidationAsync();

        await this.RefreshAssistantUIAsync();
        if (this.Form is not null)
            await this.Form.ResetValidationAsync();
    }

    private string GetResetColor() => this.SettingsManager.IsDarkMode switch
    {
        true => $"background-color: #804000",
        false => $"background-color: {this.ColorTheme.GetCurrentPalette(this.SettingsManager).Warning.Value}",
    };
    
    private string GetSendToColor() => this.SettingsManager.IsDarkMode switch
    {
        true => $"background-color: #004080",
        false => $"background-color: {this.ColorTheme.GetCurrentPalette(this.SettingsManager).InfoLighten}",
    };

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.SaveDraftIfChanged();
        this.MediaTranscriptionService.StateChanged -= this.OnMediaImportStateChanged;
        if (this.countsAsShown)
        {
            this.AssistantSessionService.SetShown(this.assistantSessionKey, false);
            this.countsAsShown = false;
        }

        this.isDisposed = true;
        try
        {
            this.formChangeTimer.Stop();
            this.formChangeTimer.Dispose();
        }
        catch
        {
            // ignore
        }
        
        base.DisposeResources();
    }

    /// <summary>Refreshes assistant actions when the shared import lane changes.</summary>
    private void OnMediaImportStateChanged(ImportOwner owner)
    {
        if (owner == this.CurrentImportOwner)
            this.InvokeAsync(async () =>
            {
                await this.ConsumeMediaOutcomeAsync();
                this.StateHasChanged();
            }).Observe($"{nameof(AssistantBase<>)}: consuming a media import outcome");
    }

    /// <summary>Consumes a terminal media notification when this assistant is visible.</summary>
    private async Task ConsumeMediaOutcomeAsync()
    {
        var outcome = this.MediaTranscriptionService.TryConsumeOutcome(this.CurrentImportOwner);
        if (outcome is null)
            return;

        if (outcome.Failures.Count > 0)
        {
            var message = string.Join('\n',outcome.Failures.Select(failure => $"{failure.FileName}: {failure.UserMessage}"));
            await this.MessageBus.SendError(new(AppIcons.VOICE_TRANSCRIPTION, message));
        }
        else if (outcome.Status is MediaImportStatus.FAILED)
        {
            await this.MessageBus.SendError(new(AppIcons.VOICE_TRANSCRIPTION, this.TB("The media file could not be transcribed.")));
        }

        if (outcome.Warnings.Count > 0)
        {
            var message = string.Join('\n',outcome.Warnings.Select(warning => $"{warning.FileName}: {warning.UserMessage}"));
            await this.MessageBus.SendWarning(new(AppIcons.VOICE_TRANSCRIPTION, message));
        }

        if (outcome.Status is MediaImportStatus.CANCELLED)
        {
            await this.MessageBus.SendWarning(new(AppIcons.VOICE_TRANSCRIPTION, this.TB("The media transcription was canceled.")));
        }
    }

    #endregion

    #region Assistant sessions

    /// <summary>
    /// Stores the current assistant UI and chat state in the active assistant session.
    /// </summary>
    /// <returns>A task that completes after the checkpoint was stored and published.</returns>
    protected Task CheckpointAssistantSession()
    {
        if (this.assistantSessionId is null)
            return Task.CompletedTask;

        return this.AssistantSessionService.CheckpointAsync(this.assistantSessionKey, this.assistantSessionId.Value, this.Title, this.ChatThread, this.CaptureAssistantSessionState(), this);
    }

    /// <summary>
    /// Allows derived assistants to restore client-only UI after a session was attached.
    /// </summary>
    /// <param name="snapshot">The assistant session snapshot that was attached.</param>
    /// <returns>A task that completes after derived UI restore work has finished.</returns>
    protected virtual Task OnAssistantSessionAttachedAsync(AssistantSessionSnapshot snapshot) => Task.CompletedTask;

    /// <summary>
    /// Allows derived assistants to restore DOM-dependent client-only UI after an attached session was rendered.
    /// </summary>
    /// <param name="snapshot">The assistant session snapshot that was rendered.</param>
    /// <returns>A task that completes after derived UI restore work has finished.</returns>
    protected virtual Task OnAssistantSessionRenderedAsync(AssistantSessionSnapshot snapshot) => Task.CompletedTask;

    /// <summary>
    /// Handles assistant session change events for the current assistant instance.
    /// </summary>
    /// <typeparam name="T">The message payload type.</typeparam>
    /// <param name="sendingComponent">The component that sent the message, if any.</param>
    /// <param name="triggeredEvent">The event that was triggered.</param>
    /// <param name="data">The message payload.</param>
    /// <returns>A task that completes after the message was processed.</returns>
    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        if (ReferenceEquals(sendingComponent, this))
            return;

        switch (triggeredEvent)
        {
            case Event.ASSISTANT_SESSION_CHANGED:
            case Event.ASSISTANT_SESSION_FINISHED:
                if (data is AssistantSessionSnapshot snapshot && snapshot.Key == this.assistantSessionKey)
                {
                    await this.AttachAssistantSession(snapshot, restoreClientOnlyContent: triggeredEvent is Event.ASSISTANT_SESSION_FINISHED);
                    if (triggeredEvent is Event.ASSISTANT_SESSION_FINISHED)
                        _ = this.AssistantSessionService.TryTakeInactiveSnapshot(this.assistantSessionKey);
                }
                break;
        }
    }

    /// <summary>
    /// Attaches the component to an existing assistant session if one is available.
    /// </summary>
    /// <returns>A task that completes after the session was attached.</returns>
    private async Task AttachAssistantSessionIfAvailable()
    {
        //
        // A draft gives way to a run, which is newer, and to a text sent here, which the user chose to work on.
        // It is taken in any case, so that a draft from before the user chose to discard inputs is gone, too:
        //
        var draft = this.AssistantSessionService.TryTakeDraft(this.assistantSessionKey);

        var snapshot = this.AssistantSessionService.TryGetSnapshot(this.assistantSessionKey);
        if (snapshot?.IsActive ?? false)
        {
            await this.AttachAssistantSession(snapshot, restoreClientOnlyContent: true);
            return;
        }

        snapshot = this.AssistantSessionService.TryTakeInactiveSnapshot(this.assistantSessionKey);
        if (snapshot is not null)
        {
            await this.AttachAssistantSession(snapshot, restoreClientOnlyContent: true);
            return;
        }

        if (draft is not null && !this.holdsSentText && this.KeepsInputsWhenLeaving)
            await this.RestoreDraft(draft);
    }

    /// <summary>
    /// Restores what this assistant held when the user left it, see SaveDraftIfChanged.
    /// </summary>
    /// <remarks>
    /// A draft is not a run, so this component takes over no session ID and does not count as attached to a
    /// session: an assistant such as the I18N one loads its data anew, as on any other start. Flags of work
    /// in progress stay as they are, see AssistantSessionStateKey.IsKeptOutOfDrafts.
    /// </remarks>
    /// <param name="draft">The draft to restore.</param>
    /// <returns>A task that completes after the component was refreshed.</returns>
    private async Task RestoreDraft(AssistantSessionSnapshot draft)
    {
        this.ImportAssistantSessionState(draft.State, isDraft: true);
        await this.OnAssistantSessionAttachedAsync(draft);
        this.pendingRenderedAssistantSessionSnapshot = draft;
        await this.RefreshAssistantUIAsync();
    }

    /// <summary>
    /// Gets whether assistants keep the inputs of the user when the user leaves them, as the user or the
    /// organization chose on the assistants page, see DataAssistantsPage.InputsWhenLeaving.
    /// </summary>
    /// <remarks>
    /// When not, an assistant behaves as before v26.12.1: it stores no draft and starts anew. Runs are not
    /// affected, since their sessions keep their state either way.
    /// </remarks>
    private bool KeepsInputsWhenLeaving => this.SettingsManager.ConfigurationData.AssistantsPage.InputsWhenLeaving is AssistantInputsWhenLeaving.KEEP_INPUTS;

    /// <summary>
    /// Stores what this assistant holds as a draft, so that it is there again when the user comes back.
    /// </summary>
    /// <remarks>
    /// While a run goes on, its session keeps the state, so there is no draft. Neither is there one while
    /// the assistant holds just its defaults, see IsWorthADraft, nor when the user chose to discard the
    /// inputs, see KeepsInputsWhenLeaving. This runs while the component is disposed, so it must neither
    /// wait nor throw.
    /// </remarks>
    private void SaveDraftIfChanged()
    {
        if (this.stateWithDefaults is null || !this.KeepsInputsWhenLeaving)
            return;

        try
        {
            if (this.AssistantSessionService.TryGetSnapshot(this.assistantSessionKey)?.IsActive ?? false)
                return;

            var state = this.CaptureAssistantSessionState();
            if (!IsWorthADraft(state, this.stateWithDefaults, this.holdsSentText))
                return;

            this.AssistantSessionService.SaveDraft(this.assistantSessionKey, this.Title, this.ChatThread, state);
        }
        catch (Exception e)
        {
            this.Logger.LogError(e, "Could not store the draft of the assistant '{AssistantTitle}'.", this.Title);
        }
    }

    /// <summary>
    /// Applies an assistant session snapshot to this component instance.
    /// </summary>
    /// <remarks>
    /// When the user leaves an assistant while it runs and comes back, this component only shows the run.
    /// The component which started it keeps working out of sight and reports every few seconds, yet its
    /// form stays as it was when the user left. So once this component has taken over a run, it takes over
    /// only what the running assistant changed since, such as the progress and the result. What the user
    /// changes here stays, just as it would in the component which started the run.
    /// </remarks>
    /// <param name="snapshot">The snapshot to attach.</param>
    /// <param name="restoreClientOnlyContent">Whether derived assistants should restore client-only UI state.</param>
    /// <returns>A task that completes after the component was refreshed.</returns>
    private async Task AttachAssistantSession(AssistantSessionSnapshot snapshot, bool restoreClientOnlyContent)
    {
        this.assistantSessionId = snapshot.SessionId;
        this.ImportAssistantSessionState(snapshot.StateChangedSince(this.lastAttachedAssistantSessionSnapshot));
        this.lastAttachedAssistantSessionSnapshot = snapshot;
        this.ChatThread = snapshot.ChatThread ?? this.ChatThread;
        this.IsProcessing = snapshot.IsActive;
        this.processingStartedAt = snapshot.IsActive ? snapshot.StartedAt : null;

        if (!snapshot.IsActive)
            this.CancellationTokenSource = null;

        if (restoreClientOnlyContent)
            await this.OnAssistantSessionAttachedAsync(snapshot);

        if (restoreClientOnlyContent)
            this.pendingRenderedAssistantSessionSnapshot = snapshot;

        await this.RefreshAssistantUIAsync();
    }

    /// <summary>
    /// Refreshes the component when it is still mounted.
    /// </summary>
    /// <param name="hasChanged">Decides whether anything visible changed, asked on the thread of the renderer, so it may read what the rendering reads; null to render in any case.</param>
    /// <returns>A task that completes after the renderer was notified.</returns>
    protected async Task RefreshAssistantUIAsync(Func<bool>? hasChanged = null)
    {
        if (this.isDisposed)
            return;

        try
        {
            await this.InvokeAsync(() =>
            {
                if (hasChanged is null || hasChanged())
                    this.StateHasChanged();
            });
        }
        catch (InvalidOperationException)
        {
            // The component may already have left the renderer while a background session is finishing.
        }
    }

    /// <summary>
    /// Captures the base assistant state and assistant-specific typed state values for session restore.
    /// </summary>
    /// <returns>A dictionary containing the current assistant state.</returns>
    private Dictionary<string, IAssistantSessionSnapshotField> CaptureAssistantSessionState()
    {
        var state = new AssistantSessionStateWriter();
        state.Set(PROVIDER_SETTINGS_STATE_KEY, this.ProviderSettings);
        state.Set(INPUT_IS_VALID_STATE_KEY, this.InputIsValid);
        state.Set(CURRENT_PROFILE_STATE_KEY, this.CurrentProfile);
        state.Set(CURRENT_CHAT_TEMPLATE_STATE_KEY, this.CurrentChatTemplate);
        state.Set(CHAT_THREAD_STATE_KEY, this.ChatThread);
        state.Set(LAST_USER_PROMPT_STATE_KEY, this.LastUserPrompt);
        state.Set(RESULTING_CONTENT_BLOCK_STATE_KEY, this.ResultingContentBlock);
        state.Set(INPUT_ISSUES_STATE_KEY, this.InputIssues);
        state.Set(IS_PROCESSING_STATE_KEY, this.IsProcessing);
        state.Set(SELECTED_TOOL_IDS_STATE_KEY, this.SelectedToolIds);
        state.Set(TRANSFERRED_RESTRICTIONS_STATE_KEY, this.transferredRestrictions);
        state.Set(CUSTOM_CHAT_SYSTEM_PROMPT_STATE_KEY, this.customChatSystemPromptOfRun);
        this.CaptureCustomAssistantSessionState(state);

        return state.ToDictionary();
    }

    /// <summary>
    /// Captures assistant-specific state values.
    /// </summary>
    /// <param name="state">The typed state writer to update.</param>
    protected virtual void CaptureCustomAssistantSessionState(AssistantSessionStateWriter state) { }

    /// <summary>
    /// Restores the base assistant state and assistant-specific typed state values from a session snapshot.
    /// </summary>
    /// <param name="state">The captured assistant state to import.</param>
    /// <param name="isDraft">Whether the state comes from a draft rather than from a run.</param>
    private void ImportAssistantSessionState(IReadOnlyDictionary<string, IAssistantSessionSnapshotField> state, bool isDraft = false)
    {
        var reader = new AssistantSessionStateReader(state, this.Title, isDraft);
        reader.Restore(PROVIDER_SETTINGS_STATE_KEY, value => this.ProviderSettings = value);
        reader.Restore(INPUT_IS_VALID_STATE_KEY, value => this.InputIsValid = value);
        reader.Restore(CURRENT_PROFILE_STATE_KEY, value => this.CurrentProfile = value);
        reader.Restore(CURRENT_CHAT_TEMPLATE_STATE_KEY, value => this.CurrentChatTemplate = value);
        reader.Restore(CHAT_THREAD_STATE_KEY, value => this.ChatThread = value);
        reader.Restore(LAST_USER_PROMPT_STATE_KEY, value => this.LastUserPrompt = value);
        reader.Restore(RESULTING_CONTENT_BLOCK_STATE_KEY, value => this.ResultingContentBlock = value);
        reader.Restore(INPUT_ISSUES_STATE_KEY, value => this.InputIssues = value);
        reader.Restore(IS_PROCESSING_STATE_KEY, value => this.IsProcessing = value);
        reader.Restore(SELECTED_TOOL_IDS_STATE_KEY, value => this.SelectedToolIds = this.ToolRegistry.NormalizeSelection(value));
        reader.Restore(TRANSFERRED_RESTRICTIONS_STATE_KEY, value => this.transferredRestrictions = value);
        reader.Restore(CUSTOM_CHAT_SYSTEM_PROMPT_STATE_KEY, value => this.customChatSystemPromptOfRun = value);
        this.RestoreCustomAssistantSessionState(reader);
    }

    /// <summary>
    /// Restores assistant-specific state values.
    /// </summary>
    /// <param name="state">The typed state reader to read from.</param>
    protected virtual void RestoreCustomAssistantSessionState(AssistantSessionStateReader state) { }

    #endregion
}
