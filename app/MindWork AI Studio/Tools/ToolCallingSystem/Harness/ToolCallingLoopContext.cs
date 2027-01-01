using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.AIJobs;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Everything one run of the tool calling loop needs besides its provider adapter.
/// </summary>
public sealed class ToolCallingLoopContext
{
    /// <summary>
    /// The chat the loop runs for. Tool results may raise its required provider confidence.
    /// </summary>
    public required ChatThread ChatThread { get; init; }

    /// <summary>
    /// The rules of this run, those of the chat unless its caller set others.
    /// </summary>
    /// <remarks>
    /// Read from the chat instead of set along with the rest, so that no provider which builds a context can forget them.
    /// </remarks>
    public ToolCallingPolicy Policy => this.ChatThread.RuntimeToolCallingPolicy ?? ToolCallingPolicy.CHAT;

    /// <summary>
    /// The tools the model may call in this run.
    /// </summary>
    public required ToolOffer Offer { get; init; }

    public required ToolExecutor ToolExecutor { get; init; }

    /// <summary>
    /// The provider running the conversation, needed to judge what a tool may return to it.
    /// </summary>
    public required IProvider Provider { get; init; }

    /// <summary>
    /// The settings of the provider and model of the request, see IProvider.CreateSettingsProvider.
    /// </summary>
    /// <remarks>
    /// For a tool which has to know the model, such as the context window it measures its result against, see
    /// ContextWindowRoom. Settings.Provider.NONE unless the caller says otherwise, so such a tool keeps to its limits.
    /// </remarks>
    public Settings.Provider ProviderSettings { get; init; } = Settings.Provider.NONE;

    /// <summary>
    /// The assistant message being built, or null when there is none to update.
    /// </summary>
    /// <remarks>
    /// The loop writes the tool traces and the live status into this instance, which is already
    /// part of the chat thread. That is how the UI learns about a running tool without the loop
    /// having to yield anything.
    /// </remarks>
    public ContentText? CurrentAssistantContent { get; init; }

    public required string ProviderInstanceName { get; init; }

    public required LLMProviders ProviderType { get; init; }

    public required string ModelId { get; init; }

    /// <summary>
    /// What the settings say about confirming tool calls, read once per request, see ToolApprovalPolicy.From.
    /// </summary>
    /// <remarks>
    /// ToolApprovalPolicy.DEFAULT unless the caller says otherwise, so a context which forgets the settings asks
    /// for every call the defaults ask for rather than letting an allowance count which the organization forbade.
    /// </remarks>
    public ToolApprovalPolicy ToolApproval { get; init; } = ToolApprovalPolicy.DEFAULT;

    /// <summary>
    /// Measures the requests of this run, with the clock of its provider.
    /// </summary>
    public ModelRequestTracker RequestTracker { get; init; } = new(TimeProvider.System);

    /// <summary>
    /// What the model knows of the files of the user in the answer of this run, so that no tool replaces one it has not read.
    /// </summary>
    public KnownFileContents KnownFileContents { get; } = new();

    /// <summary>
    /// Asks the user to confirm a tool call, when it needs confirmation.
    /// </summary>
    /// <remarks>
    /// Waits for as long as the user takes, and ends with the token: pressing stop while a call
    /// waits stops the request. Nobody can answer when there is no assistant message to show the
    /// request on, or when nobody sees the thread, see ChatThread.RuntimeAsksForToolApproval. The
    /// call then runs only when its collection was allowed beforehand, see IsAllowedForWholeChat.
    /// A call which its tool raised asks all the same, see ToolExecutor.GetCallApprovalRequirementAsync.
    /// A call which its tool refuses asks nobody, see ToolExecutor.ProposeCallAsync, and must not run either.
    /// </remarks>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="implementation">The implementation of the tool.</param>
    /// <param name="argumentsJson">The arguments the model passed.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>Whether and how the call may run, with the arguments the user changed it to, if so.</returns>
    public async Task<ToolCallApproval> ApproveToolCallAsync(ToolDefinition definition, IToolImplementation implementation, string argumentsJson, CancellationToken token)
    {
        bool requiresApproval;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            requiresApproval = ToolApprovalRules.RequiresApproval(this.ToolApproval, definition.Id, implementation, document.RootElement, this.ChatThread);
        }
        catch (JsonException)
        {
            // Arguments which cannot be read cannot run either. The executor reports them as broken:
            return ToolCallApproval.NOT_NEEDED;
        }

        if (!requiresApproval)
            return ToolCallApproval.NOT_NEEDED;

        var collectionId = this.ToolApproval.GetCollectionId(definition.Id);
        var requirement = await this.ToolExecutor.GetCallApprovalRequirementAsync(definition, implementation, argumentsJson, this.ChatThread, this.Provider, this.KnownFileContents, token);
        var isToolAllowed = ToolApprovalRules.MayApproveForWholeChat(this.ToolApproval, implementation) && this.IsAllowedForWholeChat(definition.Id, collectionId, implementation);
        if (isToolAllowed && ToolApprovalRules.MayApproveForWholeChat(this.ToolApproval, requirement))
        {
            await this.ShowApprovedToolAsync(implementation, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT);
            return ToolCallApproval.AllowedForWholeChat(requirement);
        }

        if (this.CurrentAssistantContent is null || !this.ChatThread.RuntimeAsksForToolApproval)
            return isToolAllowed ? ToolCallApproval.NOBODY_TO_CONFIRM_THIS_CALL : ToolCallApproval.NOBODY_TO_CONFIRM;

        // A question about a call which its tool refuses would only cost the user a click, so the model learns it right away:
        var proposal = await this.ToolExecutor.ProposeCallAsync(definition, implementation, argumentsJson, requirement, this.ChatThread, this.Provider, this.Offer, this.KnownFileContents, this.CurrentAssistantContent, token);
        if (proposal.IsRefused)
            return ToolCallApproval.RefusedByTool(proposal.Refusal);

        var request = new ToolApprovalRequest
        {
            ToolName = implementation.GetDisplayName(),
            ToolIcon = implementation.Icon,
            Call = proposal.Call,
            ProposeChangedCallAsync = async changedArgumentsJson =>
            {
                var changedRequirement = await this.ToolExecutor.GetCallApprovalRequirementAsync(definition, implementation, changedArgumentsJson, this.ChatThread, this.Provider, this.KnownFileContents, token);
                return await this.ToolExecutor.ProposeCallAsync(definition, implementation, changedArgumentsJson, changedRequirement, this.ChatThread, this.Provider, this.Offer, this.KnownFileContents, this.CurrentAssistantContent, token);
            },
            Policy = this.ToolApproval,
        };

        ToolApprovalDecision decision;
        this.CurrentAssistantContent.PendingToolApproval = request;
        try
        {
            await this.AnnounceAsync(this.CurrentAssistantContent);
            await this.ReportWaitingForToolApprovalAsync(true);
            decision = await request.WaitAsync(token);
        }
        finally
        {
            this.CurrentAssistantContent.PendingToolApproval = null;
            await this.ReportWaitingForToolApprovalAsync(false);
            await this.AnnounceAsync(this.CurrentAssistantContent);
        }

        // The answer counts for the call as the user saw it last, changed or not:
        var confirmedCall = request.Call;
        var wasAdjusted = request.WasAdjusted;
        switch (decision)
        {
            case ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT:
                if (request.MayApproveForWholeChat)
                    this.AllowForWholeChat(definition.Id, collectionId, implementation);

                await this.ShowApprovedToolAsync(implementation, decision);
                return ToolCallApproval.Confirmed(decision, confirmedCall, wasAdjusted);

            case ToolApprovalDecision.RUN:
                await this.ShowApprovedToolAsync(implementation, decision);
                return ToolCallApproval.Confirmed(decision, confirmedCall, wasAdjusted);

            default:
                return ToolCallApproval.DECLINED_BY_USER;
        }
    }

    /// <summary>
    /// Whether the user allowed this tool for the rest of the chat, by itself or with its collection.
    /// </summary>
    /// <remarks>
    /// The user allows a tool which asks in every mode by itself, see ChatThread.ApprovedToolIds. An allowance given
    /// beforehand for work out of sight names whole collections all the same, see ToolRunConsentService, and counts
    /// for such a tool as well. Whether an allowance counts at all is up to ToolApprovalRules.MayApproveForWholeChat.
    /// </remarks>
    /// <param name="toolId">The ID of the tool.</param>
    /// <param name="collectionId">The collection of the tool.</param>
    /// <param name="implementation">The tool.</param>
    private bool IsAllowedForWholeChat(string toolId, string collectionId, IToolImplementation implementation) =>
        this.ChatThread.ApprovedToolCollectionIds.Contains(collectionId)
        || (implementation.ApprovalRequirement is ToolApprovalRequirement.ALWAYS && this.ChatThread.ApprovedToolIds.Contains(toolId));

    /// <summary>
    /// Allows a tool for the rest of the chat: a tool which asks in every mode by itself, any other with its collection.
    /// </summary>
    /// <param name="toolId">The ID of the tool.</param>
    /// <param name="collectionId">The collection of the tool.</param>
    /// <param name="implementation">The tool.</param>
    private void AllowForWholeChat(string toolId, string collectionId, IToolImplementation implementation)
    {
        if (implementation.ApprovalRequirement is ToolApprovalRequirement.ALWAYS)
            this.ChatThread.ApprovedToolIds.Add(toolId);
        else
            this.ChatThread.ApprovedToolCollectionIds.Add(collectionId);
    }

    /// <summary>
    /// Tells whoever runs this thread that a tool call waits for confirmation, or no longer does.
    /// </summary>
    /// <remarks>
    /// A chat runs as a job, an assistant as a session, and both run on when the user leaves them.
    /// Each marks itself and notifies the user, so a confirmation never waits where nobody looks.
    /// Asked for here rather than taken as dependencies, like the job service in AnnounceAsync:
    /// only one of them knows the thread, and neither is around in every context.
    /// </remarks>
    private async Task ReportWaitingForToolApprovalAsync(bool isWaiting)
    {
        if (Program.SERVICE_PROVIDER.GetService<AIJobService>() is { } jobService)
            await jobService.SetWaitingForToolApprovalAsync(this.ChatThread.ChatId, isWaiting);

        if (Program.SERVICE_PROVIDER.GetService<AssistantSessionService>() is { } assistantSessionService)
            await assistantSessionService.SetWaitingForToolApprovalAsync(this.ChatThread.ChatId, isWaiting);
    }

    /// <summary>
    /// Tells the UI that a tool runs with the permission of the user, and how it got it.
    /// </summary>
    /// <remarks>
    /// Names only this tool, although the status of the round names all of its tools: the
    /// permission belongs to this call. The status is reset when the round ends, as always.
    /// </remarks>
    private async Task ShowApprovedToolAsync(IToolImplementation implementation, ToolApprovalDecision decision)
    {
        if (this.CurrentAssistantContent is null)
            return;

        this.CurrentAssistantContent.ToolRuntimeStatus = new ToolRuntimeStatus
        {
            IsRunning = true,
            ToolNames = [implementation.GetDisplayName()],
            Approval = decision,
        };

        await this.AnnounceAsync(this.CurrentAssistantContent);
    }

    /// <summary>
    /// Records one tool invocation for the UI.
    /// </summary>
    /// <remarks>
    /// Tells the UI right away, so a finished call shows up while the next one is still running.
    /// Waiting for the round to end would leave the user watching a list that lags behind what the
    /// model is doing.
    /// </remarks>
    public async Task AddToolInvocationAsync(ToolInvocationTrace trace)
    {
        if (this.CurrentAssistantContent is null)
            return;

        this.CurrentAssistantContent.ToolInvocations.Add(trace);
        await this.AnnounceAsync(this.CurrentAssistantContent);
    }

    /// <summary>
    /// Hands the conversation the adapter has accumulated to the assistant message.
    /// </summary>
    /// <remarks>
    /// Called after every recording, not once per round: a round which reads five web pages is the
    /// one during which the request grows the most, and a number which only moves between rounds
    /// would stand still through exactly that.
    /// </remarks>
    /// <param name="adapter">The adapter of this run, which knows what it has recorded.</param>
    public async Task PublishPendingToolConversationAsync(IToolCallingProviderAdapter adapter)
    {
        if (this.CurrentAssistantContent is null)
            return;

        this.CurrentAssistantContent.PendingToolConversation = [..adapter.RecordedRequestTexts];
        await this.AnnounceAsync(this.CurrentAssistantContent);
    }

    /// <summary>
    /// Keeps the attachments a tool handed over for the question of the answer, see ToolExecutionResult.Attachments.
    /// </summary>
    /// <remarks>
    /// Kept with the answer rather than with the chat: a call which ends after its answer was stopped then hands
    /// nothing to the next answer, and its files stay in the temporary folder, which AI Studio empties. Without an
    /// answer, as in an assistant, nobody would take them, so their files go right away.
    /// </remarks>
    /// <param name="attachments">The attachments the tool handed over.</param>
    public void KeepAttachmentsFromTools(IReadOnlyList<ManagedAttachment> attachments)
    {
        if (attachments.Count is 0)
            return;

        if (this.CurrentAssistantContent is not null)
        {
            this.CurrentAssistantContent.KeepAttachmentsFromTools(attachments);
            return;
        }

        foreach (var attachment in attachments)
            ManagedAttachment.TryDeleteOwnedFile(attachment, this.ChatThread.ChatId);
    }

    /// <summary>
    /// Tells the UI that the named tools are running.
    /// </summary>
    public async Task ShowToolRuntimeStatusAsync(IEnumerable<string> toolNames)
    {
        if (this.CurrentAssistantContent is null)
            return;

        this.CurrentAssistantContent.ToolRuntimeStatus = new ToolRuntimeStatus
        {
            IsRunning = true,
            ToolNames = [.. toolNames],
        };

        await this.AnnounceAsync(this.CurrentAssistantContent);
    }

    /// <summary>
    /// Clears the running-tool status.
    /// </summary>
    /// <remarks>
    /// Must happen on every path leaving a round, including the failing ones: a status left
    /// behind tells the user a tool is still running when nothing is.
    /// </remarks>
    public async Task ResetToolRuntimeStatusAsync()
    {
        if (this.CurrentAssistantContent is null)
            return;

        this.CurrentAssistantContent.ToolRuntimeStatus = new();
        await this.AnnounceAsync(this.CurrentAssistantContent);
    }

    /// <summary>
    /// Says that something about the running answer has changed.
    /// </summary>
    /// <remarks>
    /// Two receivers, because the screen is built from two of them. The content's own event
    /// renders the message block, which is what shows a running tool and the calls it has made.
    /// The job service renders the chat around it, and that is what recounts the tokens -- which
    /// nothing else would ask for during a tool run: the chat hears about progress one streamed
    /// chunk at a time, and a tool run produces none until it is over.<br/><br/>
    /// One method rather than two calls at each of the four places above, because the second of
    /// them is the one which is easy to forget.
    /// </remarks>
    /// <param name="content">The assistant message which changed.</param>
    private async Task AnnounceAsync(ContentText content)
    {
        await content.StreamingEvent();

        //
        // Asked for here rather than taken as a dependency: the same loop runs for the assistants,
        // where there is no job to tell and nothing which counts tokens.
        //
        var jobService = Program.SERVICE_PROVIDER.GetService<AIJobService>();
        if (jobService is not null)
            await jobService.NotifyChatActivityAsync(this.ChatThread.ChatId);
    }
}