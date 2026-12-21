using System.Collections.Concurrent;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG.RAGProcesses;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tools.AIJobs;

public sealed class AIJobService(SettingsManager settingsManager, MessageBus messageBus, ILogger<AIJobService> logger)
{
    private sealed class AIJobState
    {
        public required CancellationTokenSource CancellationTokenSource { get; init; }

        public required CancellationToken CancellationToken { get; init; }

        /// <summary>
        /// What the job works on. This is the heavy part of a job: it holds the entire chat thread.
        /// We release it once the job is done, so a finished job does not keep a chat alive for as
        /// long as the app runs. Everything a finished job still has to answer lives in the
        /// snapshot, which is small.
        /// </summary>
        public ChatGenerationRequest? ChatGenerationRequest { get; set; }

        public required AIJobSnapshot Snapshot { get; set; }

        public DateTimeOffset LastCheckpoint { get; set; }

        /// <summary>
        /// When the chat was last told that something happened which was not a streamed chunk.
        /// </summary>
        /// <remarks>
        /// Kept on the job rather than in the loop which streams, because the tool calling reports
        /// from outside that loop: it runs inside the provider call the loop is waiting on.
        /// </remarks>
        public DateTimeOffset LastActivityNotification { get; set; }

        public bool IsCompletionStarted { get; set; }

        /// <summary>
        /// The status to return to once the user answered a confirmation, see SetWaitingForToolApprovalAsync.
        /// </summary>
        public AIJobStatus StatusBeforeToolApproval { get; set; } = AIJobStatus.RUNNING;

        public readonly Lock SyncRoot = new();
    }

    private static readonly TimeSpan STREAMING_EVENT_MIN_TIME = TimeSpan.FromSeconds(3);
    
    private static readonly TimeSpan CHECKPOINT_MIN_TIME = TimeSpan.FromSeconds(3);
    
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AIJobService).Namespace, nameof(AIJobService));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(AIJobService).Namespace, nameof(AIJobService));

    private readonly ConcurrentDictionary<Guid, AIJobState> jobs = new();
    private readonly ConcurrentDictionary<Guid, Guid> activeChatJobsByChatId = new();

    public IReadOnlyCollection<AIJobSnapshot> GetSnapshots()
    {
        return this.jobs.Values
            .Select(job => job.Snapshot)
            .OrderByDescending(snapshot => snapshot.UpdatedAt)
            .ToList();
    }

    public bool HasActiveJobs => this.jobs.Values.Any(job => job.Snapshot.IsActive);

    /// <summary>
    /// Whether any chat waits for the user to confirm a tool call, see SetWaitingForToolApprovalAsync.
    /// </summary>
    public bool IsAnyChatWaitingForToolApproval => this.jobs.Values.Any(job => job.Snapshot.Status is AIJobStatus.WAITING_FOR_APPROVAL);

    public bool IsChatGenerationActive(Guid chatId)
    {
        if (!this.activeChatJobsByChatId.TryGetValue(chatId, out var jobId))
            return false;

        return this.jobs.TryGetValue(jobId, out var job) && job.Snapshot.IsActive;
    }

    public AIJobSnapshot? TryGetChatSnapshot(Guid chatId)
    {
        if (!this.activeChatJobsByChatId.TryGetValue(chatId, out var jobId))
            return this.jobs.Values
                .Select(job => job.Snapshot)
                .Where(snapshot => snapshot.Kind is AIJobKind.CHAT_GENERATION && snapshot.SubjectId == chatId)
                .MaxBy(snapshot => snapshot.UpdatedAt);

        return this.jobs.TryGetValue(jobId, out var activeJob) ? activeJob.Snapshot : null;
    }

    public ChatThread? TryGetLiveChatThread(Guid chatId)
    {
        if (!this.activeChatJobsByChatId.TryGetValue(chatId, out var jobId))
            return null;

        return this.jobs.TryGetValue(jobId, out var job) ? job.ChatGenerationRequest?.ChatThread : null;
    }

    /// <summary>
    /// Says that the answer of a chat has moved without a chunk having arrived.
    /// </summary>
    /// <remarks>
    /// A model which calls tools asks several times before it says anything, and while it does,
    /// this service sits in the provider call and hands nothing to the screen. But the request is
    /// growing the whole time -- every tool result travels with the next round -- and the chat is
    /// what recounts the tokens when it renders. Without this, the only thing which would ever ask
    /// again is the ten-second heartbeat of the token tracker.
    ///
    /// Throttled like the streamed chunks, and by the same setting: a round which calls five tools
    /// in a row must not turn into five renders of the whole chat when somebody asked us to go easy
    /// on their battery.
    ///
    /// A chat without a running job is not an error. The same tool calling loop runs for the
    /// assistants, which have no job behind them and no token count to update.
    /// </remarks>
    /// <param name="chatId">The chat whose answer moved.</param>
    public async Task NotifyChatActivityAsync(Guid chatId)
    {
        if (!this.activeChatJobsByChatId.TryGetValue(chatId, out var jobId))
            return;

        if (!this.jobs.TryGetValue(jobId, out var job))
            return;

        lock (job.SyncRoot)
        {
            var now = DateTimeOffset.Now;
            if (settingsManager.ConfigurationData.App.IsSavingEnergy && now - job.LastActivityNotification < STREAMING_EVENT_MIN_TIME)
                return;

            job.LastActivityNotification = now;
        }

        await this.NotifyChangedAsync(job);
    }

    /// <summary>
    /// Says that the answer of a chat waits for the user to confirm a tool call, or no longer does.
    /// </summary>
    /// <remarks>
    /// A chat runs on when the user leaves it, so a confirmation may wait where nobody looks. The
    /// workspaces show the state of the job, and a chat which is not in front gets a notification
    /// on top. A chat without a running job is not an error: assistants run the same loop.
    /// </remarks>
    /// <param name="chatId">The chat whose answer waits.</param>
    /// <param name="isWaiting">True when a call waits for confirmation, false when the user answered.</param>
    public async Task SetWaitingForToolApprovalAsync(Guid chatId, bool isWaiting)
    {
        if (!this.activeChatJobsByChatId.TryGetValue(chatId, out var jobId))
            return;

        if (!this.jobs.TryGetValue(jobId, out var job))
            return;

        bool mustNotify;
        var hasStoppedWaiting = false;
        lock (job.SyncRoot)
        {
            if (job.IsCompletionStarted)
                return;

            if (isWaiting)
            {
                job.StatusBeforeToolApproval = job.Snapshot.Status;
                job.Snapshot = job.Snapshot with
                {
                    Status = AIJobStatus.WAITING_FOR_APPROVAL,
                    UpdatedAt = DateTimeOffset.Now,
                };
            }
            else if (job.Snapshot.Status is AIJobStatus.WAITING_FOR_APPROVAL)
            {
                hasStoppedWaiting = true;
                job.Snapshot = job.Snapshot with
                {
                    Status = job.StatusBeforeToolApproval,
                    UpdatedAt = DateTimeOffset.Now,
                };
            }

            mustNotify = isWaiting && !job.Snapshot.IsForeground;
        }

        await this.NotifyChangedAsync(job);
        if (mustNotify)
            await this.NotifyWaitingForToolApprovalAsync(job);
        else if (hasStoppedWaiting)
            await messageBus.HideNotification(ToolApprovalNotifications.ForChat(job.Snapshot.SubjectId));
    }

    public async Task<AIJobSnapshot?> TryStartChatGenerationAsync(ChatGenerationRequest request)
    {
        if (this.activeChatJobsByChatId.TryGetValue(request.ChatThread.ChatId, out var existingJobId))
            return this.jobs.TryGetValue(existingJobId, out var existingJob) ? existingJob.Snapshot : null;

        // The answer names who writes it from the start, also while it waits for the provider:
        request.AIText.Author = AnswerAuthor.Of(request.ProviderSettings);

        var jobId = Guid.NewGuid();
        var rootJobId = request.ParentJobId ?? jobId;
        var snapshot = new AIJobSnapshot
        {
            JobId = jobId,
            Kind = AIJobKind.CHAT_GENERATION,
            SubjectId = request.ChatThread.ChatId,
            ParentJobId = request.ParentJobId,
            RootJobId = rootJobId,
            Priority = request.Priority,
            IsForeground = request.IsForeground,
            SchedulingClass = AIJobSchedulingClass.TOP_LEVEL_USER_JOB,
            Status = AIJobStatus.WAITING_FOR_REMOTE,
            Title = request.ChatThread.Name,
            ProviderId = request.ProviderSettings.Id,
            ModelId = request.ProviderSettings.Model.Id,
            UpdatedAt = DateTimeOffset.Now,
        };

        var cancellationTokenSource = new CancellationTokenSource();
        var state = new AIJobState
        {
            CancellationTokenSource = cancellationTokenSource,
            CancellationToken = cancellationTokenSource.Token,
            ChatGenerationRequest = request,
            Snapshot = snapshot,
            LastCheckpoint = DateTimeOffset.MinValue,
        };

        if (!this.activeChatJobsByChatId.TryAdd(request.ChatThread.ChatId, jobId))
        {
            state.CancellationTokenSource.Dispose();
            return this.TryGetChatSnapshot(request.ChatThread.ChatId);
        }

        if (!this.jobs.TryAdd(jobId, state))
        {
            this.activeChatJobsByChatId.TryRemove(request.ChatThread.ChatId, out _);
            state.CancellationTokenSource.Dispose();
            return null;
        }

        request.AIText.InitialRemoteWait = true;
        request.AIText.IsStreaming = false;
        await this.CheckpointChatAsync(state, force: true);
        await this.NotifyChangedAsync(state);

        //
        // Unwrap matters here: StartNew with an async delegate hands back a task which completes as soon
        // as the generation started, wrapping the task which does the actual work. Watching the outer one
        // would tell us nothing about how the generation itself ended.
        //
        Task.Factory.StartNew(async () => await this.RunChatGenerationAsync(state), TaskCreationOptions.LongRunning).Unwrap().Observe($"{nameof(AIJobService)}: running a chat generation");
        return state.Snapshot;
    }

    public async Task CancelAsync(Guid jobId)
    {
        if (!this.jobs.TryGetValue(jobId, out var job))
            return;

        lock (job.SyncRoot)
        {
            if (job.IsCompletionStarted)
                return;
        }

        try
        {
            if (!job.CancellationTokenSource.IsCancellationRequested)
                await job.CancellationTokenSource.CancelAsync();
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        await this.CompleteChatGenerationAsync(job, AIJobStatus.CANCELED);
    }

    public async Task CancelChatGenerationAsync(Guid chatId)
    {
        if (!this.activeChatJobsByChatId.TryGetValue(chatId, out var jobId))
            return;

        await this.CancelAsync(jobId);
    }

    /// <summary>
    /// Tells the running jobs of a subject, such as a chat, whether it is in the foreground.
    /// </summary>
    /// <remarks>
    /// A subject coming to the foreground also shows how its finished jobs ended, so these count as
    /// seen from then on, see <see cref="AIJobSnapshot.IsOutcomeSeen"/>.
    /// </remarks>
    public async Task SetForegroundAsync(AIJobKind kind, Guid subjectId, bool isForeground)
    {
        var matchingJobs = this.jobs.Values
            .Where(job => job.Snapshot.Kind == kind && job.Snapshot.SubjectId == subjectId)
            .Where(job => job.Snapshot.IsActive || (isForeground && !job.Snapshot.IsOutcomeSeen))
            .ToList();

        foreach (var job in matchingJobs)
        {
            //
            // Decided under the lock, since a job may have finished since the query above. One which
            // finished in the meantime counts as seen only when its subject comes to the foreground:
            //
            bool leftWhileWaiting;
            bool returnedWhileWaiting;
            lock (job.SyncRoot)
            {
                // The user leaves a chat which waits for a confirmation, so the request is out of sight from now on:
                leftWhileWaiting = !isForeground && job.Snapshot.IsForeground && job.Snapshot.Status is AIJobStatus.WAITING_FOR_APPROVAL;

                // The user comes back to it, and the request stands in front of them again:
                returnedWhileWaiting = isForeground && job.Snapshot.Status is AIJobStatus.WAITING_FOR_APPROVAL;
                if (job.Snapshot.IsActive)
                    job.Snapshot = job.Snapshot with
                    {
                        IsForeground = isForeground,
                        UpdatedAt = DateTimeOffset.Now,
                    };

                // Not a change of the job itself, which is why the time of its last update stays:
                else if (isForeground)
                    job.Snapshot = job.Snapshot with { IsOutcomeSeen = true };

                else
                    continue;
            }

            await this.NotifyChangedAsync(job);
            if (leftWhileWaiting)
                await this.NotifyWaitingForToolApprovalAsync(job);
            else if (returnedWhileWaiting)
                await messageBus.HideNotification(ToolApprovalNotifications.ForChat(job.Snapshot.SubjectId));
        }
    }

    /// <summary>
    /// Tells the user that a chat which is out of sight waits for a confirmation.
    /// </summary>
    /// <remarks>
    /// Sent when the confirmation begins while the chat is out of sight, and when the user leaves
    /// a chat which waits: in both cases, only the notification tells them. It stays until the user
    /// closes it or nothing waits anymore: the user answered, came back to the chat, or the answer
    /// ended. One per chat, see ToolApprovalNotifications.
    /// </remarks>
    private Task NotifyWaitingForToolApprovalAsync(AIJobState job) => ToolApprovalNotifications.ShowAsync(messageBus, ToolApprovalNotifications.ForChat(job.Snapshot.SubjectId), TA("The chat '{0}' is waiting for you to confirm a tool call."), job.Snapshot.Title);

    private async Task RunChatGenerationAsync(AIJobState state)
    {
        var request = state.ChatGenerationRequest;
        if (request is null)
            return;

        var token = state.CancellationToken;

        try
        {
            token.ThrowIfCancellationRequested();

            var provider = request.ProviderSettings.CreateProvider();
            var chatThread = request.ChatThread;

            // Checked on its own, so that the user learns what to change:
            if (settingsManager.IsProviderProhibited(request.ProviderSettings.UsedLLMProvider))
            {
                logger.LogError("The provider of chat '{ChatId}' is prohibited by the organization. Skipping the AI process.", chatThread.ChatId);
                await this.CompleteChatGenerationAsync(state, AIJobStatus.FAILED, TA("The use of this provider has been prohibited by your organization. Please select a different provider."));
                return;
            }

            if (!chatThread.IsLLMProviderAllowed(provider))
            {
                logger.LogError("The provider is not allowed for chat '{ChatId}' due to data security reasons. Skipping the AI process.", chatThread.ChatId);
                await this.CompleteChatGenerationAsync(state, AIJobStatus.FAILED, TB("The selected provider is not allowed for this chat."));
                return;
            }

            if (!await this.CheckSelectedModelAvailability(provider, request.ProviderSettings.Model, token))
            {
                await this.CompleteChatGenerationAsync(state, AIJobStatus.FAILED, TB("The selected model is not available."));
                return;
            }

            token.ThrowIfCancellationRequested();

            try
            {
                var rag = new AISrcSelWithRetCtxVal();
                if (request.LastUserPrompt is not null)
                {
                    chatThread = await rag.ProcessAsync(provider, request.ProviderSettings.Model, request.LastUserPrompt, chatThread, token);
                    request.ChatThread = chatThread;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                await this.CompleteChatGenerationAsync(state, AIJobStatus.CANCELED);
                return;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Skipping the RAG process due to an error.");

                //
                // The answer is about to be created without the data the user expected it to use.
                // Without this message, that answer is indistinguishable from one that did use it:
                //
                await MessageBus.INSTANCE.SendWarning(new(AppIcons.DATA_SOURCE, TA("Your data sources could not be used. This answer was created without them.")));
            }

            token.ThrowIfCancellationRequested();

            // Read each attached document once, before the request sends it, see ChatThread.StoreAttachedDocumentsAsync:
            await chatThread.StoreAttachedDocumentsAsync(settingsManager.ConfigurationData.Chat.ReadChangedAttachmentsAgain);
            token.ThrowIfCancellationRequested();

            var lastStreamingEvent = DateTimeOffset.MinValue;
            if (!TrySetWaitingForRemote(state, token))
                return;

            // What the request carries, for telling later whether a report still describes this chat:
            var blocksSent = chatThread.Blocks.Count;

            await this.NotifyChangedAsync(state);
            await foreach (var contentStreamChunk in provider.StreamChatCompletion(request.ProviderSettings.Model, chatThread, settingsManager, token))
            {
                if (!TryApplyStreamChunk(state, contentStreamChunk, blocksSent, token))
                    break;

                var now = DateTimeOffset.Now;
                if (!settingsManager.ConfigurationData.App.IsSavingEnergy || now - lastStreamingEvent > STREAMING_EVENT_MIN_TIME)
                {
                    lastStreamingEvent = now;
                    await this.NotifyChangedAsync(state);
                }

                await this.CheckpointChatAsync(state);
            }

            //
            // An answer which stopped early says so itself, see ContentText.End. A chat which is not
            // open meanwhile shows the mark of a failed answer, as with an error, see ChatIndicator:
            //
            var status = token.IsCancellationRequested
                ? AIJobStatus.CANCELED
                : request.AIText.End is ToolCallingRoundEnd.COMPLETE ? AIJobStatus.COMPLETED : AIJobStatus.FAILED;

            await this.CompleteChatGenerationAsync(state, status);
        }
        catch (OperationCanceledException)
        {
            await this.CompleteChatGenerationAsync(state, AIJobStatus.CANCELED);
        }
        catch (ProviderRequestException e)
        {
            logger.LogError(e, "The provider request failed for chat generation job '{JobId}'. Status={StatusCode}, Reason='{ReasonPhrase}', Body='{ResponseBody}'", state.Snapshot.JobId, e.StatusCode, e.ReasonPhrase, e.ResponseBody);
            RemoveEmptyAIResponse(state);
            await this.CompleteChatGenerationAsync(state, AIJobStatus.FAILED, e.UserMessage);
            await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, e.UserMessage));
        }
        catch (Exception e)
        {
            logger.LogError(e, "The chat generation job '{JobId}' failed.", state.Snapshot.JobId);
            await this.CompleteChatGenerationAsync(state, AIJobStatus.FAILED, e.Message);
            await MessageBus.INSTANCE.SendError(new(AppIcons.ANSWER_STREAM, string.Format(TB("The AI job failed. The message is: '{0}'"), e.Message)));
        }
    }

    private async Task CompleteChatGenerationAsync(AIJobState state, AIJobStatus status, string errorMessage = "")
    {
        lock (state.SyncRoot)
        {
            if (state.IsCompletionStarted)
                return;

            state.IsCompletionStarted = true;
        }

        var request = state.ChatGenerationRequest;
        if (request is null)
            return;

        var aiText = request.AIText;
        aiText.InitialRemoteWait = false;
        aiText.IsStreaming = false;
        aiText.CompleteText();
        aiText.EndToolRun();
        aiText.CompletedAt = DateTimeOffset.Now;

        RemoveEmptyAIResponse(state);

        //
        // What the tools of the answer handed over goes to its question, however the answer ended: a document the AI
        // read stays worth keeping when the user stopped the answer, or when the provider failed. Before the last
        // checkpoint, which moves the files into the folder of the chat:
        //
        var attachmentsFromTools = aiText.TakeAttachmentsFromTools();
        if (attachmentsFromTools.Count > 0)
        {
            foreach (var leftOut in request.ChatThread.AttachToQuestion(aiText, attachmentsFromTools))
                ManagedAttachment.TryDeleteOwnedFile(leftOut, request.ChatThread.ChatId);

            // The provider reported the first round of the request, which knew nothing of the documents the next request sends, see ChatThread.ReportedHistoryFor:
            aiText.ReportedUsage = null;
        }

        //
        // Before the last checkpoint, so that the stored chat refers to what the AI received instead
        // of holding it. An answer which was removed for being empty keeps nothing:
        //
        if (request.ChatThread.Blocks.Any(block => ReferenceEquals(block.Content, aiText)))
            await aiText.StoreReceivedContentAsync(request.ChatThread.ChatId);

        lock (state.SyncRoot)
        {
            state.Snapshot = state.Snapshot with
            {
                Status = status,
                ErrorMessage = errorMessage,
                UpdatedAt = DateTimeOffset.Now,

                // The open chat shows how its answer ended; any other learns it once it opens, see SetForegroundAsync:
                IsOutcomeSeen = state.Snapshot.IsForeground,
            };
        }

        this.activeChatJobsByChatId.TryRemove(request.ChatThread.ChatId, out _);

        // A confirmation the answer still waited for, e.g., when the user stopped it, waits no more:
        await messageBus.HideNotification(ToolApprovalNotifications.ForChat(request.ChatThread.ChatId));
        await this.CheckpointChatAsync(state, force: true);
        await this.NotifyChangedAsync(state);
        await messageBus.SendMessage(null, Event.AI_JOB_FINISHED, state.Snapshot);
        state.CancellationTokenSource.Dispose();

        //
        // The chat is stored and everyone was told about it, so nothing needs the request anymore.
        // Releasing it here is what keeps a finished job from holding an entire chat thread — even
        // one the user has deleted in the meantime. We do it under the lock, because that is where
        // every other access to the state happens:
        //
        lock (state.SyncRoot)
        {
            state.ChatGenerationRequest = null;
        }

        this.PruneCompletedJobs(state.Snapshot);
    }

    /// <summary>
    /// Drops the finished jobs which nothing needs anymore.
    /// </summary>
    /// <remarks>
    /// What the app asks for is the outcome of the last generation of a chat, cf. TryGetChatSnapshot.
    /// Everything older than that is a history no one reads, and it would grow for as long as the
    /// app runs. Active jobs are never touched, and neither is the job we just finished.
    /// </remarks>
    /// <param name="latest">The snapshot of the job which just finished.</param>
    private void PruneCompletedJobs(AIJobSnapshot latest)
    {
        var supersededJobIds = this.jobs.Values
            .Select(job => job.Snapshot)
            .Where(snapshot => snapshot.Kind == latest.Kind)
            .Where(snapshot => snapshot.SubjectId == latest.SubjectId)
            .Where(snapshot => snapshot.JobId != latest.JobId)
            .Where(snapshot => !snapshot.IsActive)
            .Select(snapshot => snapshot.JobId)
            .ToList();

        foreach (var jobId in supersededJobIds)
            this.jobs.TryRemove(jobId, out _);
    }

    private static void RemoveEmptyAIResponse(AIJobState state)
    {
        var request = state.ChatGenerationRequest;
        if (request is null)
            return;

        var aiText = request.AIText;
        if (!aiText.IsEmpty)
            return;

        var aiBlock = request.ChatThread.Blocks
            .LastOrDefault(block => ReferenceEquals(block.Content, aiText));

        if (aiBlock is not null)
            request.ChatThread.Blocks.Remove(aiBlock);
    }

    private static bool TrySetWaitingForRemote(AIJobState state, CancellationToken token)
    {
        lock (state.SyncRoot)
        {
            if (state.IsCompletionStarted || token.IsCancellationRequested || state.ChatGenerationRequest is null)
                return false;

            state.ChatGenerationRequest.AIText.InitialRemoteWait = true;
            return true;
        }
    }

    private static bool TryApplyStreamChunk(AIJobState state, ContentStreamChunk contentStreamChunk, int blocksSent, CancellationToken token)
    {
        lock (state.SyncRoot)
        {
            if (state.IsCompletionStarted || token.IsCancellationRequested || state.ChatGenerationRequest is null)
                return false;

            state.ChatGenerationRequest.AIText.ApplyStreamChunk(contentStreamChunk, state.ChatGenerationRequest.ProviderSettings.Model.Id, blocksSent);

            if (state.Snapshot.Status is not AIJobStatus.RUNNING)
            {
                state.Snapshot = state.Snapshot with
                {
                    Status = AIJobStatus.RUNNING,
                    UpdatedAt = DateTimeOffset.Now,
                };
            }

            return true;
        }
    }

    private async Task NotifyChangedAsync(AIJobState state)
    {
        lock (state.SyncRoot)
        {
            //
            // A released request keeps its last known title: the job is done, so there is nothing
            // left to read a newer one from.
            //
            state.Snapshot = state.Snapshot with
            {
                Title = state.ChatGenerationRequest?.ChatThread.Name ?? state.Snapshot.Title,
                UpdatedAt = DateTimeOffset.Now,
            };
        }

        await messageBus.SendMessage(null, Event.AI_JOB_CHANGED, state.Snapshot);
    }

    /// <summary>
    /// Stores the chat of a job, at most once per <see cref="CHECKPOINT_MIN_TIME"/> unless forced.
    /// </summary>
    /// <remarks>
    /// Only while the place of the chat, a workspace or not, stores chats automatically. Whoever stores
    /// chats manually decides when a chat reaches the disk, with its save button, and whoever stores no
    /// chat wants none on the disk at all. Storing it here anyway would put every message on the disk
    /// the moment it is sent, and overwrite what the user saved by hand with what they did not save. The
    /// chat marks the answer as unsaved instead, once the job is done.<br/><br/>
    ///
    /// The storage mode is read every time rather than once for the job: whoever changes it while an
    /// answer is being written gets what the chat reads when the answer is done.
    /// </remarks>
    /// <param name="state">The job whose chat to store.</param>
    /// <param name="force">True stores the chat even when the last checkpoint was just now.</param>
    private async Task CheckpointChatAsync(AIJobState state, bool force = false)
    {
        var request = state.ChatGenerationRequest;
        if (request is null || !settingsManager.ConfigurationData.Workspace.IsStoredAutomatically(request.ChatThread.WorkspaceId))
            return;

        var now = DateTimeOffset.Now;
        if (!force && now - state.LastCheckpoint < CHECKPOINT_MIN_TIME)
            return;

        state.LastCheckpoint = now;
        await WorkspaceBehaviour.StoreChatAsync(request.ChatThread);
    }

    private static bool ModelsMatch(Model modelA, Model modelB)
    {
        var idA = modelA.Id.Trim();
        var idB = modelB.Id.Trim();
        return string.Equals(idA, idB, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> CheckSelectedModelAvailability(IProvider provider, Model chatModel, CancellationToken token = default)
    {
        if (chatModel.IsSystemModel)
            return true;

        if (string.IsNullOrWhiteSpace(chatModel.Id))
        {
            logger.LogWarning("Skipping AI request because model ID is null or white space.");
            return false;
        }

        if (!provider.HasModelLoadingCapability)
            return true;

        IReadOnlyList<Model> loadedModels;
        try
        {
            var modelLoadResult = await provider.GetTextModels(token: token);
            if (!modelLoadResult.Success)
            {
                var userMessage = modelLoadResult.FailureReason.ToUserMessage(provider.InstanceName);
                if (!string.IsNullOrWhiteSpace(userMessage))
                    await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, userMessage));

                logger.LogWarning("Skipping selected model availability check for '{ProviderInstanceName}' (provider={ProviderType}) because loading the model list failed with reason {FailureReason}.", provider.InstanceName, provider.Provider, modelLoadResult.FailureReason);
                return false;
            }

            loadedModels = modelLoadResult.Models;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Skipping selected model availability check for '{ProviderInstanceName}' (provider={ProviderType}) because the model list could not be loaded.", provider.InstanceName, provider.Provider);
            return true;
        }

        var availableModels = loadedModels.Where(model => !string.IsNullOrWhiteSpace(model.Id)).ToList();
        if (availableModels.Count == 0)
        {
            var emptyModelsMessage = string.Format(
                TB("We could load models from '{0}', but the provider did not return any usable text models."),
                provider.InstanceName);

            await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, emptyModelsMessage));
            logger.LogWarning("Skipping AI request because there are no models available from '{ProviderInstanceName}' (provider={ProviderType}).", provider.InstanceName, provider.Provider);
            return false;
        }

        if (availableModels.Any(model => ModelsMatch(model, chatModel)))
            return true;

        var message = string.Format(
            TA("The selected model '{0}' is no longer available from '{1}' (provider={2}). Please adapt your provider settings."),
            chatModel.Id,
            provider.InstanceName,
            provider.Provider);

        await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, message));
        logger.LogWarning("Skipping AI request because model '{ModelId}' is not available from '{ProviderInstanceName}' (provider={ProviderType}).", chatModel.Id, provider.InstanceName, provider.Provider);
        return false;
    }
}