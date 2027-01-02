using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Agents.Runtime;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// Lets the planning of an agent team ask the user a question about the task.
/// </summary>
/// <remarks>
/// The call lasts until the user answers. Nobody filters the answer: it comes from the user.
/// </remarks>
/// <param name="settingsManager">The settings, which say whether the agent team is switched on.</param>
public sealed class AskUserTool(SettingsManager settingsManager) : AgentControlTool(settingsManager)
{
    private const string QUESTION_ARGUMENT = "question";
    private const string OPTIONS_ARGUMENT = "options";

    private const string OPTIONS_EXPECTATION = "a list of answers to choose from, or an empty list";

    /// <summary>
    /// How long the question may be.
    /// </summary>
    private const int MAX_QUESTION_LENGTH = 1_000;

    /// <summary>
    /// How many answers the user can choose from at least, when there are any.
    /// </summary>
    private const int MIN_OPTIONS = 2;

    /// <summary>
    /// How many answers the user can choose from at most.
    /// </summary>
    private const int MAX_OPTIONS = 6;

    /// <summary>
    /// How long each of these answers may be.
    /// </summary>
    private const int MAX_OPTION_LENGTH = 200;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AskUserTool).Namespace, nameof(AskUserTool));

    /// <inheritdoc />
    protected override string ToolId => ToolSelectionRules.ASK_USER_TOOL_ID;

    /// <inheritdoc />
    protected override string DescriptionForModel => "Ask the user one question about the task, and wait for the answer.";

    /// <inheritdoc />
    protected override string Instructions =>
        $"""
        Ask the user with `{ToolSelectionRules.ASK_USER_TOOL_ID}` when the plan depends on something only they can know or decide, such as which of two goals counts more.
        - Look first whether a file, a mail, or another source answers the question. Once the user approved the plan, nobody can ask them anymore.
        - Ask one question per call, in the language of the user, short and without technical terms. Do not ask for a go-ahead: the user approves the plan anyway.
        - Offer `{OPTIONS_ARGUMENT}` when a few answers are likely. The user can always write another one.
        - When `answer` is null, the user leaves it to you: choose what fits the task best, and say so in the plan.
        """;

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder Parameters => ToolParameterSchemaBuilder.Create()
        .RequiredString(QUESTION_ARGUMENT, $"The question, at most {MAX_QUESTION_LENGTH} characters.")
        .RequiredStringArray(OPTIONS_ARGUMENT, $"{MIN_OPTIONS} to {MAX_OPTIONS} short answers to choose from, or an empty list.");

    /// <inheritdoc />
    public override string Icon => AppIcons.TOOL_ASK_USER;

    /// <inheritdoc />
    public override string GetDisplayName() => TB("Ask the User");

    /// <inheritdoc />
    public override string GetDescription() => TB("Lets an agent ask a question before it plans a task.");

    /// <inheritdoc />
    public override ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        GetRun(context.ChatThread);
        return ValueTask.FromResult<ToolCallDescription?>(new([new(TB("The AI wants to ask this question: {0}"), [ToolCallValue.Of(ReadQuestion(arguments).Text)])]));
    }

    /// <inheritdoc />
    public override async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var answer = await GetRun(context.ChatThread).AskUserAsync(ReadQuestion(arguments), token);
        return new()
        {
            JsonContent = new JsonObject
            {
                ["answer"] = string.IsNullOrWhiteSpace(answer) ? null : answer.Trim(),
            },
        };
    }

    private static AgentQuestion ReadQuestion(JsonElement arguments)
    {
        var question = ToolArgumentReader.ReadRequiredString(arguments, QUESTION_ARGUMENT);
        if (question.Length > MAX_QUESTION_LENGTH)
            throw new ArgumentException($"Argument '{QUESTION_ARGUMENT}' must be at most {MAX_QUESTION_LENGTH} characters long, but had {question.Length}.");

        if (ToolArgumentReader.ReadRequiredValues(arguments, OPTIONS_ARGUMENT, OPTIONS_EXPECTATION).Count is 0)
            return new(question, []);

        var options = ToolArgumentReader.ReadRequiredLines(arguments, OPTIONS_ARGUMENT, MAX_OPTIONS, MAX_OPTION_LENGTH);
        return options.Count >= MIN_OPTIONS
            ? new(question, options)
            : throw new ArgumentException($"Argument '{OPTIONS_ARGUMENT}' must hold at least {MIN_OPTIONS} different answers, or none.");
    }
}