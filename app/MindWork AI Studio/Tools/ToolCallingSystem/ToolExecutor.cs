using System.Buffers;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;
using AIStudio.Tools.Web;

namespace AIStudio.Tools.ToolCallingSystem;

public sealed class ToolExecutor(ToolSettingsService toolSettingsService, ToolRegistry toolRegistry, PromptInjectionGuardService promptInjectionGuardService, ILogger<ToolExecutor> logger)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolExecutor).Namespace, nameof(ToolExecutor));

    private const string INVALID_TOOL_CALL_ERROR = "The tool call was invalid.";

    /// <summary>
    /// What the trace keeps of an argument the tool marked as sensitive, see IToolImplementation.SensitiveTraceArgumentNames.
    /// </summary>
    private const string MASKED_ARGUMENT = "*****";

    /// <summary>
    /// How the arguments are read for running a tool: every name only once per object.
    /// </summary>
    /// <remarks>
    /// JSON allows a name twice, and readers disagree on which of the values counts. A tool reads one
    /// of them, while the check for addresses the model wrote into its call reads both, and a provider
    /// which receives the call back may read the other. A call which names an argument twice therefore
    /// does not run, and the message of the parser, which names the argument but quotes none of the
    /// values, goes back to the model. The trace reads the arguments without this rule, so that the
    /// user still sees what the model sent.
    /// </remarks>
    private static readonly JsonDocumentOptions EXECUTION_ARGUMENT_OPTIONS = new()
    {
        AllowDuplicateProperties = false,
    };

    public ToolCallOutcome CreateInvalidToolCallResult(string toolCallId, int order)
    {
        logger.LogWarning(
            "Rejected invalid tool call. ToolCallId={ToolCallId}, Order={Order}, Status={Status}",
            toolCallId,
            order,
            ToolInvocationTraceStatus.ERROR);
        return new ToolCallOutcome(INVALID_TOOL_CALL_ERROR, new ToolInvocationTrace
        {
            Order = order,
            ToolName = "Invalid tool call",
            ToolCallId = toolCallId,
            Status = ToolInvocationTraceStatus.ERROR,
            StatusMessage = INVALID_TOOL_CALL_ERROR,
            Result = INVALID_TOOL_CALL_ERROR,
        });
    }

    /// <summary>
    /// The outcome of a call which did not run, because the user declined it or nobody could confirm it.
    /// </summary>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="implementation">The implementation of the tool.</param>
    /// <param name="argumentsJson">The arguments the model passed.</param>
    /// <param name="order">The number of the call in this answer.</param>
    /// <param name="messageForModel">What the model reads instead of a result, see ToolApprovalRules.</param>
    /// <param name="approval">DECLINE when the user declined, NONE when nobody could confirm the call.</param>
    /// <returns>The outcome, with a trace in the state DECLINED.</returns>
    public ToolCallOutcome CreateDeclinedResult(string toolCallId, ToolDefinition definition, IToolImplementation implementation, string argumentsJson, int order, string messageForModel, ToolApprovalDecision approval)
    {
        logger.LogInformation("Tool execution was declined. ToolName={ToolName}, ToolCallId={ToolCallId}, Status={Status}", definition.Function.Name, toolCallId, ToolInvocationTraceStatus.DECLINED);
        return new ToolCallOutcome(messageForModel, new ToolInvocationTrace
        {
            Order = order,
            ToolId = definition.Id,
            ToolName = implementation.GetDisplayName(),
            ToolIcon = implementation.Icon,
            ToolCallId = toolCallId,
            Status = ToolInvocationTraceStatus.DECLINED,
            Approval = approval,

            //
            // No status message: the message is meant for the model, and it already stands as the
            // result. The user learns what happened from the status and the notice of the answer.
            //
            Arguments = FormatTraceArguments(argumentsJson, implementation),
            Result = messageForModel,
        });
    }

    /// <summary>
    /// The arguments of a call the way the user sees them, with the sensitive ones masked and the length instead of the content of a file.
    /// </summary>
    /// <param name="argumentsJson">The arguments the model passed.</param>
    /// <param name="implementation">The tool, which names these arguments.</param>
    /// <returns>The arguments by name, or none when they cannot be read.</returns>
    public static Dictionary<string, string> FormatTraceArguments(string argumentsJson, IToolImplementation implementation)
    {
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            return FormatArguments(document.RootElement, implementation);
        }

        // The latter for a text which ends in the middle of a character, such as an emoji: it is valid JSON, but no text.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>
    /// The arguments of a call as its trace keeps them, see WriteTraceArgumentsJson; empty when they cannot be read.
    /// </summary>
    /// <param name="argumentsJson">The arguments the model passed.</param>
    /// <param name="implementation">The tool, which names the arguments to treat in their own way.</param>
    private static string FormatTraceArgumentsJson(string argumentsJson, IToolImplementation implementation)
    {
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            return WriteTraceArgumentsJson(document.RootElement, implementation);
        }

        // The latter for a text which ends in the middle of a character, see FormatTraceArguments:
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The outcome of a call which its tool refused before anybody was asked to confirm it, see ProposeCallAsync.
    /// </summary>
    /// <remarks>
    /// The model and the user read the same as after a run which failed for this reason.
    /// </remarks>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="implementation">The implementation of the tool.</param>
    /// <param name="argumentsJson">The arguments the model passed.</param>
    /// <param name="order">The number of the call in this answer.</param>
    /// <param name="refusal">Why the tool refused the call.</param>
    /// <returns>The outcome, with a trace in the state of the refusal.</returns>
    public ToolCallOutcome CreateRefusedResult(string toolCallId, ToolDefinition definition, IToolImplementation implementation, string argumentsJson, int order, ToolCallRefusal refusal)
    {
        logger.LogWarning("Refused a tool call without asking for its confirmation. ToolName={ToolName}, ToolCallId={ToolCallId}, Status={Status}, Reason={Reason}", definition.Function.Name, toolCallId, refusal.Status, refusal.Message);
        var message = refusal.Status is ToolInvocationTraceStatus.ERROR ? DescribeError(refusal.Message) : refusal.Message;
        return CreateFailedOutcome(toolCallId, definition, implementation, order, refusal.Status, message, refusal.ErrorCode, FormatTraceArguments(argumentsJson, implementation), FormatTraceArgumentsJson(argumentsJson, implementation));
    }

    /// <summary>
    /// Prepares a call for its confirmation: what it is about to do, and what the user may change about it, or why its tool refuses it.
    /// </summary>
    /// <remarks>
    /// Reads the arguments and the settings the same way as a call does, so the tool describes what would run, see
    /// IToolImplementation.DescribeCallAsync. A tool which describes nothing gets its arguments listed, and so does one
    /// which fails to describe the call for a reason which says nothing about the call. A call which the tool refuses while
    /// describing it, or which AI Studio would not run anyway, comes back as a refusal, so nobody confirms it in vain.
    /// Throws only when the request is stopped.
    /// </remarks>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="implementation">The implementation of the tool.</param>
    /// <param name="argumentsJson">The arguments of the call, as the model sent them or as the user changed them.</param>
    /// <param name="requirement">How firmly the call insists on being confirmed with these arguments, see GetCallApprovalRequirementAsync.</param>
    /// <param name="chatThread">The chat the call was made in.</param>
    /// <param name="provider">The provider the call came from.</param>
    /// <param name="offer">The tools of the answer.</param>
    /// <param name="knownFileContents">What the model knows of the files of the user in this answer.</param>
    /// <param name="recordInto">The answer which lists what the filter removed from the message of a refusal, or null.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>The call for the confirmation, or its refusal.</returns>
    public async Task<ToolCallProposal> ProposeCallAsync(ToolDefinition definition, IToolImplementation implementation, string argumentsJson, ToolApprovalRequirement requirement, ChatThread chatThread, IProvider provider, ToolOffer offer, KnownFileContents knownFileContents, IPromptInjectionRecorder? recordInto, CancellationToken token)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson, EXECUTION_ARGUMENT_OPTIONS);
        }
        catch (JsonException exception)
        {
            return ToolCallProposal.Refused(new ToolCallRefusal(ToolInvocationTraceStatus.ERROR, exception.Message));
        }

        // An action as for a run, since a refusal may quote what others wrote, such as the columns of a table:
        await using var reportingScope = promptInjectionGuardService.BeginAction(recordInto: recordInto);
        using (document)
        {
            // Set as soon as the tool is asked, so a message without it is our own:
            ToolCallDescriptionContext? context = null;
            ToolCallDescription? description = null;
            try
            {
                CheckMayRun(implementation, chatThread);
                context = await this.CreateDescriptionContextAsync(definition, chatThread, provider, offer, knownFileContents, reportingScope);
                description = await implementation.DescribeCallAsync(document.RootElement, context, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is ArgumentException or FileUnreadableException)
            {
                // The readers of the tool refuse the arguments, or the file they name, and the run would refuse them the same way:
                return ToolCallProposal.Refused(new ToolCallRefusal(ToolInvocationTraceStatus.ERROR, await this.FilterMessageAsync(implementation, exception.Message, context is not null, reportingScope)));
            }
            catch (ToolExecutionBlockedException exception)
            {
                return ToolCallProposal.Refused(new ToolCallRefusal(ToolInvocationTraceStatus.BLOCKED, await this.FilterMessageAsync(implementation, exception.Message, context is not null, reportingScope), GetErrorCode(implementation, exception)));
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Could not describe a tool call for its confirmation, so its arguments are listed instead. ToolName={ToolName}", definition.Function.Name);
            }

            // What the user sees of the arguments when the tool says nothing itself, read without the rules of a run:
            description ??= DescribeArguments(FormatTraceArguments(argumentsJson, implementation));
            var adjustment = context is null ? null : await this.FindCallAdjustmentAsync(definition, implementation, document.RootElement, context, token);
            return ToolCallProposal.ToConfirm(new ProposedToolCall(argumentsJson, requirement, description, adjustment));
        }
    }

    /// <summary>
    /// Refuses a call whose tool may not run now, whatever its arguments say.
    /// </summary>
    /// <remarks>
    /// The request offers only what was allowed when it began, before its first round. Since then, a tool which reads a
    /// mailbox may have restricted the chat, and the model can still call a tool it was offered, with the mail content in
    /// its arguments. A tool may also have gone away, e.g., when its plugin was removed.
    /// </remarks>
    /// <param name="implementation">The tool.</param>
    /// <param name="chatThread">The chat the call was made in.</param>
    /// <exception cref="ToolExecutionBlockedException">The tool may not run now.</exception>
    private static void CheckMayRun(IToolImplementation implementation, ChatThread chatThread)
    {
        if (GetBlockReason(implementation, chatThread) is { } reason)
            throw new ToolExecutionBlockedException(reason);
    }

    /// <summary>
    /// Why a tool may not run now, although it was offered when the request began, see CheckMayRun.
    /// </summary>
    /// <param name="implementation">The tool.</param>
    /// <param name="chatThread">The chat.</param>
    /// <returns>The reason, for the user and the model, or null when the tool may run.</returns>
    internal static string? GetBlockReason(IToolImplementation implementation, ChatThread chatThread)
    {
        var outboundDataRestriction = chatThread.RequiredOutboundDataRestriction;
        if (!ToolSelectionRules.IsOutboundDataAllowed(outboundDataRestriction.Restriction, implementation))
            return outboundDataRestriction.GetToolBlockedMessage(Program.SERVICE_PROVIDER.GetRequiredService<SettingsManager>().ConfigurationData);

        return implementation.IsAvailable ? null : TB("This tool is no longer available, so AI Studio did not run it.");
    }

    /// <summary>
    /// Finds out what the user may change about a call before confirming it, see IToolImplementation.GetCallAdjustmentAsync.
    /// </summary>
    /// <remarks>
    /// Throws only when the request is stopped.
    /// </remarks>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="implementation">The implementation of the tool.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="context">What the tool described the call with.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>What the user may change, or null when nothing.</returns>
    private async Task<ToolCallAdjustment?> FindCallAdjustmentAsync(ToolDefinition definition, IToolImplementation implementation, JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token)
    {
        try
        {
            return await implementation.GetCallAdjustmentAsync(arguments, context, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not find out what the user may change about a tool call, so its confirmation offers no change. ToolName={ToolName}", definition.Function.Name);
            return null;
        }
    }

    /// <summary>
    /// Finds out how firmly a call insists on being confirmed, see IToolImplementation.GetCallApprovalRequirementAsync.
    /// </summary>
    /// <remarks>
    /// Never less than the requirement of the tool, and that one alone unless the tool asks in every mode anyway. A call
    /// which the tool refuses, e.g., because it cannot read the arguments, stays with it as well, since the run refuses
    /// the call the same way. When the tool fails to answer for any other reason, the call counts as one which has to be
    /// confirmed by itself. Throws only when the request is stopped.
    /// </remarks>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="implementation">The implementation of the tool.</param>
    /// <param name="argumentsJson">The arguments of the call.</param>
    /// <param name="chatThread">The chat the call was made in.</param>
    /// <param name="provider">The provider the call came from.</param>
    /// <param name="knownFileContents">What the model knows of the files of the user in this answer.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>The requirement of the call.</returns>
    public async Task<ToolApprovalRequirement> GetCallApprovalRequirementAsync(ToolDefinition definition, IToolImplementation implementation, string argumentsJson, ChatThread chatThread, IProvider provider, KnownFileContents knownFileContents, CancellationToken token)
    {
        var requirement = implementation.ApprovalRequirement;
        if (requirement is not ToolApprovalRequirement.ALWAYS)
            return requirement;

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson, EXECUTION_ARGUMENT_OPTIONS);
            var context = await this.CreateDescriptionContextAsync(definition, chatThread, provider, ToolOffer.EMPTY, knownFileContents);
            return ToolApprovalRules.StricterOf(requirement, await implementation.GetCallApprovalRequirementAsync(document.RootElement, context, token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or FileUnreadableException or ToolExecutionBlockedException)
        {
            return requirement;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not find out whether a tool call has to be confirmed by itself, so the user is asked about it. ToolName={ToolName}", definition.Function.Name);
            return ToolApprovalRequirement.EVERY_CALL;
        }
    }

    /// <summary>
    /// What a tool needs to describe a call, to say what the user may change about it, or whether it has to be confirmed by itself.
    /// </summary>
    private async Task<ToolCallDescriptionContext> CreateDescriptionContextAsync(ToolDefinition definition, ChatThread chatThread, IProvider provider, ToolOffer offer, KnownFileContents knownFileContents, PromptInjectionReportingScope? reportingScope = null)
    {
        var settingsManager = Program.SERVICE_PROVIDER.GetRequiredService<SettingsManager>();
        return new ToolCallDescriptionContext
        {
            ChatThread = chatThread,
            Provider = provider,
            ProviderConfidence = provider.Provider.GetConfidence(settingsManager).Level,
            MinimumProviderConfidence = toolRegistry.GetMinimumProviderConfidence(definition),
            OfferedToolDefinitions = offer.Tools.Select(tool => tool.Definition).ToList(),
            KnownFileContents = knownFileContents,
            CalculationResults = this.CreateCalculationResultStore(chatThread),
            SettingsManager = settingsManager,
            SettingsValues = await toolSettingsService.GetSettingsAsync(definition),
            PromptInjectionScope = reportingScope,
        };
    }

    /// <summary>
    /// The store for the calculation results of a chat, or null for a thread which keeps none, see ChatCalculationResults.For.
    /// </summary>
    private CalculationResultStore? CreateCalculationResultStore(ChatThread chatThread) => ChatCalculationResults.For(chatThread) is { } place ? new(place, logger) : null;

    /// <summary>
    /// Describes a call by its arguments, for a tool which does not describe its calls itself.
    /// </summary>
    private static ToolCallDescription DescribeArguments(Dictionary<string, string> details) => details.Count is 0
        ? new([new ToolCallSentence(TB("The AI wants to call the tool without any details."))])
        : new([new ToolCallSentence(TB("The AI wants to call the tool with the following details:"))]) { Details = details };

    public static bool IsValidArgumentsJson(string? argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(argumentsJson))
            return false;

        try
        {
            using var document = JsonDocument.Parse(argumentsJson);
            return document.RootElement.ValueKind is JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a function name consists of 1 to 64 ASCII letters, digits, underscores, or hyphens.
    /// </summary>
    /// <remarks>
    /// The rule OpenAI states for function names. Our own definitions have to meet it to be offered
    /// at all, and every name a model returned has to meet it to be sent back in the conversation:
    /// vLLM checks the calls of the history with exactly this rule when it serves a Mistral model,
    /// and it rejects the whole request over a single name which breaks it.
    /// </remarks>
    public static bool IsValidFunctionName(string? functionName) =>
        !string.IsNullOrWhiteSpace(functionName) &&
        functionName.Length <= 64 &&
        functionName.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    public async Task<ToolCallOutcome> ExecuteAsync(
        string toolCallId,
        string toolName,
        string argumentsJson,
        ToolOffer offer,
        IProvider provider,
        ChatThread chatThread,
        int order,
        AIStudio.Settings.Provider? providerSettings = null,
        Action<ToolProgress>? reportProgress = null,
        IPromptInjectionRecorder? recordInto = null,
        ToolApprovalRequirement confirmedRequirement = ToolApprovalRequirement.BY_MODE,
        KnownFileContents? knownFileContents = null,
        ProposedToolCall? confirmedCall = null,
        CancellationToken token = default)
    {
        var runnableTool = offer.Find(toolName);
        Dictionary<string, string> formattedArguments = [];
        var traceArgumentsJson = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            formattedArguments = FormatArguments(document.RootElement, runnableTool?.Implementation);
            traceArgumentsJson = WriteTraceArgumentsJson(document.RootElement, runnableTool?.Implementation);
        }

        // The latter for a text which ends in the middle of a character, see FormatTraceArguments:
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            //
            // Only the trace loses its arguments here; the execution below parses the same JSON
            // again and reports a broken call properly. The message says which call it was, but
            // nothing about its content: arguments may carry secrets, and a parser message quotes
            // the text it stumbled over.
            //
            logger.LogWarning("Could not read the arguments of a tool call for its trace. ToolName={ToolName}, ToolCallId={ToolCallId}", toolName, toolCallId);
        }

        logger.LogInformation(
            "Starting tool execution. ToolName={ToolName}, ToolCallId={ToolCallId}",
            toolName,
            toolCallId);
        var stopwatch = Stopwatch.StartNew();
        if (runnableTool is null)
        {
            var error = this.CreateError(toolName);
            logger.LogWarning("Completed tool execution. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.BLOCKED);
            return new ToolCallOutcome(error, new ToolInvocationTrace
            {
                Order = order,
                ToolId = toolName,
                ToolName = toolName,
                ToolCallId = toolCallId,
                Status = ToolInvocationTraceStatus.BLOCKED,
                StatusMessage = TB("The tool is not available here."),
                Arguments = formattedArguments,
                ArgumentsJson = traceArgumentsJson,
                Result = error,
            });
        }

        var definition = runnableTool.Definition;
        var implementation = runnableTool.Implementation;

        //
        // One action for the whole call, whoever filters its result: what was removed is reported once the
        // call ends, and the answer lists it. The executor filters for a tool which cannot do so itself, see
        // ToolResultFiltering.BY_HOST. Then, only an error the tool itself threw is filtered: the messages of
        // the executor are its own.
        //
        await using var reportingScope = promptInjectionGuardService.BeginAction(recordInto: recordInto);
        var isFilteredByHost = implementation.ResultFiltering is ToolResultFiltering.BY_HOST;
        var isToolRunning = false;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson, EXECUTION_ARGUMENT_OPTIONS);
            var settingsManager = Program.SERVICE_PROVIDER.GetRequiredService<SettingsManager>();
            var settingsValues = await toolSettingsService.GetSettingsAsync(definition);

            // Right before the run, also for a call which was confirmed: that may have taken the user a while.
            CheckMayRun(implementation, chatThread);

            isToolRunning = true;
            var result = await RunAsync(implementation, document.RootElement, new ToolExecutionContext
            {
                Definition = definition,
                ChatThread = chatThread,
                Provider = provider,
                ProviderSettings = providerSettings ?? AIStudio.Settings.Provider.NONE,
                OfferedToolDefinitions = offer.Tools.Select(tool => tool.Definition).ToList(),
                Offer = offer,
                KnownFileContents = knownFileContents ?? new(),
                CalculationResults = this.CreateCalculationResultStore(chatThread),
                ToolCallId = toolCallId,
                SettingsManager = settingsManager,
                SettingsValues = settingsValues,
                ProviderConfidence = provider.Provider.GetConfidence(settingsManager).Level,
                MinimumProviderConfidence = toolRegistry.GetMinimumProviderConfidence(definition),
                ConfirmedRequirement = confirmedRequirement,
                ConfirmedCall = confirmedCall,
                ReportProgress = reportProgress ?? (_ => { }),
                PromptInjectionScope = reportingScope,
            }, token);
            isToolRunning = false;

            // Outside the time limit of the tool, which covers the tool alone:
            if (isFilteredByHost)
            {
                this.DiscardAttachments(result, toolName, toolCallId);
                result = await ToolResultHostFilter.FilterAsync(result, implementation.GetDisplayName(), promptInjectionGuardService, reportingScope);
            }

            logger.LogInformation("Completed tool execution. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.SUCCESS);

            var resultModelContent = result.ToModelContent();
            var toolInvocationTrace = new ToolInvocationTrace
            {
                Order = order,
                ToolId = definition.Id,
                ToolName = implementation.GetDisplayName(),
                ToolIcon = implementation.Icon,
                ToolCallId = toolCallId,
                Status = ToolInvocationTraceStatus.SUCCESS,
                WasExecuted = true,
                Arguments = formattedArguments,
                ArgumentsJson = traceArgumentsJson,
                WrittenFiles = [..result.WrittenFiles],
                MailboxChangeIds = [..result.MailboxChangeIds],
                ComputedFormulas = result.ComputedFormulas,
                Result = result.TextContent ?? string.Empty,
                JsonResult = result.JsonContent,
            };

            return new ToolCallOutcome(resultModelContent, toolInvocationTrace)
            {
                RequiredProviderConfidence = result.RequiredProviderConfidence,
                RequiredDataSecurity = result.RequiredDataSecurity,
                RequiredOutboundDataRestriction = result.RequiredOutboundDataRestriction,
                Sources = result.Sources,
                Passages = result.Passages,
                ReturnedWebAddresses = [..result.WebAddressesFromTools, ..result.WebAddressesCountAsGiven ? FindReturnedWebAddresses(result, document.RootElement) : []],
                Attachments = result.Attachments,
                KnownFileContents = result.KnownFileContents,
                StoredResults = result.StoredResults,
                LoadedToolIds = result.LoadedToolIds,
                Chart = result.Chart,
            };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            logger.LogInformation("Completed tool execution. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, "CANCELED");
            throw;
        }
        catch (ToolExecutionBlockedException exception)
        {
            logger.LogWarning("Tool execution was blocked. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}, Reason={Reason}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.BLOCKED, exception.Message);

            var message = await this.FilterMessageAsync(implementation, exception.Message, isToolRunning, reportingScope);
            return CreateOutcome(ToolInvocationTraceStatus.BLOCKED, message, GetErrorCode(implementation, exception));
        }
        catch (TimeLimitExceededException exception)
        {
            logger.LogWarning("Tool execution exceeded its time limit. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}, TimeLimitMs={TimeLimitMs}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.ERROR, exception.TimeLimit.TotalMilliseconds);
            return CreateOutcome(ToolInvocationTraceStatus.ERROR, exception.Message);
        }
        catch (Exception exception)
        {
            // A web page which answers with an HTTP error, e.g., one which is gone, is the doing of its server, and a stack trace would only say where AI Studio read the answer:
            if (exception is WebPageHttpErrorException httpError)
                logger.LogWarning("Tool execution failed, because a web page answered with HTTP {HttpStatusCode}. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}, Reason={Reason}", (int)httpError.StatusCode, toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.ERROR, httpError.Message);

            // So are a server which takes too long, an address which returns something else than a page, and a document or a file without readable text, such as a scanned PDF:
            else if (exception is WebPageTimeoutException or WebPageUnsupportedContentTypeException or WebDocumentUnreadableException or FileUnreadableException)
                logger.LogWarning("Tool execution failed, because a web page, a document, or a file could not be read in time or at all. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}, Reason={Reason}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.ERROR, exception.Message);

            // And a server which cannot be reached or closes the connection, such as a wiki without the VPN:
            else if (exception is WebPageUnreachableException unreachable)
                logger.LogWarning("Tool execution failed, because a web page could not be reached. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}, Reason={Reason}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.ERROR, unreachable.Reason);

            // And a database of scientific literature which is down or wants fewer requests:
            else if (exception is ScholarlyDatabaseException)
                logger.LogWarning("Tool execution failed, because a database of scientific literature did not answer. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}, Reason={Reason}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.ERROR, exception.Message);
            else
                logger.LogError(exception, "Tool execution failed. ToolName={ToolName}, ToolCallId={ToolCallId}, DurationMs={DurationMs}, Status={Status}", toolName, toolCallId, stopwatch.ElapsedMilliseconds, ToolInvocationTraceStatus.ERROR);

            var message = await this.FilterMessageAsync(implementation, exception.Message, isToolRunning, reportingScope);
            return CreateOutcome(ToolInvocationTraceStatus.ERROR, DescribeError(message));
        }

        ToolCallOutcome CreateOutcome(ToolInvocationTraceStatus status, string message, string errorCode = "") => CreateFailedOutcome(toolCallId, definition, implementation, order, status, message, errorCode, formattedArguments, traceArgumentsJson);
    }

    /// <summary>
    /// Filters the message of a call which failed, for a tool which cannot do so itself, see ToolResultFiltering.BY_HOST.
    /// </summary>
    /// <param name="implementation">The tool.</param>
    /// <param name="message">The message.</param>
    /// <param name="isFromTool">Whether the tool itself wrote the message. Those of the executor are our own, so they stay as they are.</param>
    /// <param name="reportingScope">The action of the call.</param>
    private async Task<string> FilterMessageAsync(IToolImplementation implementation, string message, bool isFromTool, PromptInjectionReportingScope reportingScope) => isFromTool && implementation.ResultFiltering is ToolResultFiltering.BY_HOST
        ? await ToolResultHostFilter.FilterMessageAsync(message, implementation.GetDisplayName(), promptInjectionGuardService, reportingScope)
        : message;

    /// <summary>
    /// The code the model reads with a refusal; empty for a tool whose result AI Studio filters, since the code would arrive unchecked.
    /// </summary>
    private static string GetErrorCode(IToolImplementation implementation, ToolExecutionBlockedException exception) => implementation.ResultFiltering is ToolResultFiltering.BY_HOST ? string.Empty : exception.ErrorCode;

    /// <summary>
    /// The outcome of a call which brought nothing, because it failed or was refused.
    /// </summary>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="implementation">The implementation of the tool.</param>
    /// <param name="order">The number of the call in this answer.</param>
    /// <param name="status">ERROR or BLOCKED.</param>
    /// <param name="message">What the user and the model read.</param>
    /// <param name="errorCode">The code the model reads with the message; empty when there is none.</param>
    /// <param name="formattedArguments">The arguments as the user sees them, see FormatTraceArguments.</param>
    /// <param name="traceArgumentsJson">The arguments as the trace keeps them, see ToolInvocationTrace.ArgumentsJson.</param>
    private static ToolCallOutcome CreateFailedOutcome(string toolCallId, ToolDefinition definition, IToolImplementation implementation, int order, ToolInvocationTraceStatus status, string message, string errorCode, Dictionary<string, string> formattedArguments, string traceArgumentsJson) => new(DescribeErrorForModel(message, errorCode), new ToolInvocationTrace
    {
        Order = order,
        ToolId = definition.Id,
        ToolName = implementation.GetDisplayName(),
        ToolIcon = implementation.Icon,
        ToolCallId = toolCallId,
        Status = status,
        StatusMessage = message,
        Arguments = formattedArguments,
        ArgumentsJson = traceArgumentsJson,
        Result = message,
    });

    /// <summary>
    /// Runs a tool, within its own time limit if it has one, see IToolImplementation.ExecutionTimeout.
    /// </summary>
    /// <remarks>
    /// Once the time is up, the token of the tool is cancelled, and the executor stops waiting even
    /// for a tool which ignores it: a TimeLimitExceededException then names the limit. A tool without
    /// a limit runs exactly as before, ended by its request only.
    /// </remarks>
    private static async Task<ToolExecutionResult> RunAsync(IToolImplementation implementation, JsonElement arguments, ToolExecutionContext context, CancellationToken token)
    {
        if (implementation.ExecutionTimeout is not { } timeLimit || timeLimit <= TimeSpan.Zero)
            return await implementation.ExecuteAsync(arguments, context, token);

        using var timeLimitSource = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeLimitSource.CancelAfter(timeLimit);
        try
        {
            return await implementation.ExecuteAsync(arguments, context, timeLimitSource.Token).WaitAsync(timeLimitSource.Token);
        }
        catch (OperationCanceledException) when (timeLimitSource.IsCancellationRequested && !token.IsCancellationRequested)
        {
            throw new TimeLimitExceededException(timeLimit);
        }
    }

    /// <summary>
    /// A tool which did not finish within its own time limit.
    /// </summary>
    /// <param name="timeLimit">The time limit of the tool.</param>
    private sealed class TimeLimitExceededException(TimeSpan timeLimit) : Exception(string.Format(TB("The tool did not finish within {0} seconds, so AI Studio stopped waiting for it."), timeLimit.TotalSeconds.ToString("0.##", I18N.I.Culture)))
    {
        public TimeSpan TimeLimit => timeLimit;
    }

    private string CreateError(string toolName) => $"Tool '{toolName}' is not available.";

    /// <summary>
    /// What the user and the model read about a call which failed, rather than being blocked.
    /// </summary>
    private static string DescribeError(string message) => $"Tool execution failed: {message}";

    /// <summary>
    /// What the model reads instead of a result: the message, together with its code when there is one.
    /// </summary>
    private static string DescribeErrorForModel(string message, string errorCode) => string.IsNullOrEmpty(errorCode)
        ? message
        : new JsonObject { ["error"] = new JsonObject { ["code"] = errorCode, ["message"] = message } }.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS);

    /// <summary>
    /// Drops the files a tool handed over, when AI Studio filters its result, see ToolResultFiltering.BY_HOST.
    /// </summary>
    /// <remarks>
    /// The filter sees the result only, while the text of an attachment reaches the model beside it, see
    /// ToolExecutionResult.Attachments, so it would arrive unchecked. ToolResultHostFilter therefore takes no
    /// attachment over, and nobody takes their staged files anymore: they go right away, and whatever cannot be
    /// deleted now goes when AI Studio empties its temporary folder.
    /// </remarks>
    /// <param name="result">What the tool returned.</param>
    /// <param name="toolName">The function name of the tool, for the log.</param>
    /// <param name="toolCallId">The ID of the call, for the log.</param>
    private void DiscardAttachments(ToolExecutionResult result, string toolName, string toolCallId)
    {
        if (result.Attachments.Count is 0)
            return;

        logger.LogWarning("Discarded the attachments of a tool whose result AI Studio filters, since their text would reach the model unchecked. ToolName={ToolName}, ToolCallId={ToolCallId}, Count={Count}", toolName, toolCallId, result.Attachments.Count);
        foreach (var attachment in result.Attachments)
        {
            try
            {
                ManagedAttachment.TryDeleteOwnedFile(attachment, null);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Could not delete the staged file of a discarded attachment. ToolName={ToolName}, ToolCallId={ToolCallId}, Reason={Reason}", toolName, toolCallId, exception.Message);
            }
        }
    }

    /// <summary>
    /// The web addresses in a result which did not come from the model.
    /// </summary>
    /// <remarks>
    /// An address which stands in one of the arguments, even as a part of one, is an echo of what
    /// the model wrote and is left out. Case does not matter for that, so a tool which writes the
    /// host in lower case does not slip one through, and neither does a tool which writes the same
    /// request in another encoding, since an address in the arguments also counts by its request
    /// key. The texts are compared as the JSON values read, so an escape in the JSON cannot hide an
    /// echo either.
    /// </remarks>
    private static HashSet<string> FindReturnedWebAddresses(ToolExecutionResult result, JsonElement arguments)
    {
        var argumentTexts = new List<string>();
        JsonStringValues.Collect(arguments, argumentTexts);

        var argumentRequestKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var address in argumentTexts.SelectMany(WebAddresses.Find))
            if (WebAddresses.TryCreateRequestKey(address, out var requestKey))
                argumentRequestKeys.Add(requestKey);

        var resultTexts = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.TextContent))
            resultTexts.Add(result.TextContent);

        JsonStringValues.Collect(result.JsonContent, resultTexts);

        var requestKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var address in resultTexts.SelectMany(WebAddresses.Find))
        {
            if (argumentTexts.Any(argument => argument.Contains(address, StringComparison.OrdinalIgnoreCase)))
                continue;

            if (WebAddresses.TryCreateRequestKey(address, out var requestKey) && !argumentRequestKeys.Contains(requestKey))
                requestKeys.Add(requestKey);
        }

        return requestKeys;
    }

    /// <summary>
    /// The arguments of a call which the user changed, as the model reads them, see ToolApprovalRules.ARGUMENTS_CHANGED_BY_USER.
    /// </summary>
    /// <remarks>
    /// The model wrote the content of a file itself and need not read it a second time, so its length stands there instead.
    /// </remarks>
    /// <param name="argumentsJson">The arguments the call ran with.</param>
    /// <param name="implementation">The tool, which names the arguments with the content of a file; null when there is none of this name.</param>
    public static string DescribeChangedArguments(string argumentsJson, IToolImplementation? implementation)
    {
        if (implementation is not { ContentTraceArgumentNames.Count: > 0 } || JsonNode.Parse(argumentsJson) is not JsonObject arguments)
            return argumentsJson;

        foreach (var contentName in implementation.ContentTraceArgumentNames)
        {
            // Structured content, such as the rows of a table, counts as it was written, cf. ReadArgumentText:
            if (arguments[contentName] is { } value)
                arguments[contentName] = ToolCallHistoryNote.DescribeLeftOutContent((value is JsonValue text && text.TryGetValue<string>(out var content) ? content : value.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS)).Length);
        }

        return arguments.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS);
    }

    /// <param name="rootElement">The arguments.</param>
    /// <param name="implementation">The tool, which names the arguments to treat in their own way; null when there is none of this name.</param>
    private static Dictionary<string, string> FormatArguments(JsonElement rootElement, IToolImplementation? implementation)
    {
        if (rootElement.ValueKind is not JsonValueKind.Object)
            return [];

        var sensitiveNames = implementation?.SensitiveTraceArgumentNames;
        var contentNames = implementation?.ContentTraceArgumentNames;
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in rootElement.EnumerateObject())
        {
            if (sensitiveNames?.Contains(property.Name) is true)
                arguments[property.Name] = MASKED_ARGUMENT;
            else if (contentNames?.Contains(property.Name) is true)
                arguments[property.Name] = string.Format(TB("Length in characters: {0}"), ReadArgumentText(property.Value).Length.ToString("N0", I18N.I.Culture));
            else
                arguments[property.Name] = ReadArgumentText(property.Value);
        }

        return arguments;
    }

    private static string ReadArgumentText(JsonElement value) => value.ValueKind is JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();

    /// <summary>
    /// The arguments of a call as one JSON object for its trace, without the values of the sensitive ones and with the length instead of the content of a file.
    /// </summary>
    /// <remarks>
    /// Each value is written as the model passed it, so that its JSON type survives, see
    /// ToolInvocationTrace.ArgumentsJson. A name which appears twice is written once: such a call
    /// never runs, see EXECUTION_ARGUMENT_OPTIONS, and only the calls which ran show their arguments
    /// to the model later on.
    /// </remarks>
    /// <param name="rootElement">The arguments.</param>
    /// <param name="implementation">The tool, which names the arguments to treat in their own way; null when there is none of this name.</param>
    private static string WriteTraceArgumentsJson(JsonElement rootElement, IToolImplementation? implementation)
    {
        if (rootElement.ValueKind is not JsonValueKind.Object)
            return string.Empty;

        var sensitiveNames = implementation?.SensitiveTraceArgumentNames;
        var contentNames = implementation?.ContentTraceArgumentNames;
        var writtenNames = new HashSet<string>(StringComparer.Ordinal);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var property in rootElement.EnumerateObject())
            {
                if (sensitiveNames?.Contains(property.Name) is true || !writtenNames.Add(property.Name))
                    continue;

                if (contentNames?.Contains(property.Name) is true)
                    writer.WriteString(property.Name, ToolCallHistoryNote.DescribeLeftOutContent(ReadArgumentText(property.Value).Length));
                else
                    property.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
