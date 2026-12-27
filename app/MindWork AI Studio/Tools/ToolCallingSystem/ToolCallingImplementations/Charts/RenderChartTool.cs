using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat.Charts;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Charts;

/// <summary>
/// Shows data which the model passes as a chart in its answer, at the place where it calls the tool.
/// </summary>
/// <remarks>
/// The model passes the kind of chart, its texts, and its data, but no colors: the chat view styles the
/// chart after the chart design system. The tool checks the spec with ChatChartValidator and hands it
/// on through ToolExecutionResult.Chart; the model only learns whether the chart is shown.<br/><br/>
/// Nothing leaves AI Studio, and the result holds nothing from outside, so the tool needs neither a
/// provider confidence nor the prompt injection filter. The text of the answer gets a table of the data
/// next to the chart, so that copying, exporting, and the model in a later message keep the data, see
/// ChatChartMarkdown.
/// </remarks>
public sealed class RenderChartTool : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(RenderChartTool).Namespace, nameof(RenderChartTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(RenderChartTool).Namespace, nameof(RenderChartTool));

    /// <summary>
    /// What the model reads after a chart was accepted.
    /// </summary>
    internal const string SHOWN_MESSAGE = "The user now sees the chart at this point of your answer, together with a table of its data. Do not repeat the data as a table or list. Continue your answer, e.g., with what the chart shows.";

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Use `render_chart` whenever numbers are clearer as a chart, or the user asks for one. Never chart numbers with characters, Mermaid, or a script instead, unless the user asks for that.";

    public string ImplementationKey => ToolSelectionRules.RENDER_CHART_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.RENDER_CHART_TOOL_ID,
        ImplementationKey = ToolSelectionRules.RENDER_CHART_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        //
        // The chart stands in a message of the chat. An assistant hands its answer on as text, and some read
        // it by machine, such as the slides of the slide assistant, where the table of a chart only gets in the way:
        //
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT],
        },

        SystemPromptInstructions = $"""
                                   {USAGE_RULE} Charts suit comparisons, developments over time, shares of a whole, and relations between two numbers.
                                   - Chart only data you have: from the conversation, from attachments, or from the results of other tools. Never make up numbers for a chart; say what is missing instead.
                                   - The chart appears where you call the tool. Write the text which leads to it first, then call the tool, then continue with what the chart shows.
                                   - The user also gets a table of the data, so do not repeat the data as a table or list.
                                   - Choose the type by the question: `bar` compares categories, `hbar` suits long names and rankings, `stacked` shows parts per category, `line` and `area` show developments, `donut` shows up to five shares of one whole, `scatter` relates two numbers, `heatmap` shows a grid of values, and `kpi` shows up to six key figures.
                                   - Give no colors; the app styles the chart.
                                   - When the tool refuses a chart, its message lists everything to correct.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.RENDER_CHART_TOOL_ID,

            //
            // The first sentence names what people ask for, since the tool search finds the tool by these words,
            // and shows only this sentence when nothing matched:
            //
            DescriptionForLLM = "Visualize data inside your answer as a chart, graph, or diagram: bar, line, area, pie or donut, scatter plot, heatmap, or key figures. The app styles the chart. It appears at the point of your answer where you call this tool, together with a table of its data.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredEnum(RenderChartArguments.TYPE, "The kind of chart.", [..RenderChartArguments.TYPES])
                .RequiredString(RenderChartArguments.TITLE, $"The title, which states what the chart shows, in the language of the conversation; at most {ChatChartValidator.MAX_TITLE_LENGTH} characters.")
                .RequiredEnum(RenderChartArguments.X_AXIS, "What the entries of `x` are: `category` for names, `time` for ISO 8601 timestamps with Z or an offset, strictly increasing, e.g., 2026-03-01T00:00:00Z, and `number` for numbers, as `scatter` needs them.", [..RenderChartArguments.AXES])
                .RequiredStringArray(RenderChartArguments.X, $"The entries of the x axis, in order: the categories, timestamps, or numbers. For `heatmap`, the columns; for `kpi`, the names of the figures. At most {ChatChartValidator.MAX_ENTRIES}.")
                .RequiredObjectArray(RenderChartArguments.SERIES, $"The series, each with exactly one value per entry of `x`, in the same order. At most {ChatChartValidator.MAX_SERIES}; for `heatmap`, the rows, at most {ChatChartValidator.MAX_HEATMAP_ROWS}. `donut` and `kpi` take exactly one series.",
                    ToolParameterSchemaBuilder.Create()
                        .RequiredString(RenderChartArguments.SERIES_NAME, "The name of the series, shown in the legend.")
                        .RequiredNumberArray(RenderChartArguments.SERIES_DATA, "The values, finite numbers, one per entry of `x`."))
                .OptionalString(RenderChartArguments.X_LABEL, "Optional: the name of the x axis, e.g., Quarter.")
                .OptionalString(RenderChartArguments.UNIT, "Optional: the unit of all values, e.g., % or million EUR.")
                .OptionalString(RenderChartArguments.SUBTITLE, "Optional: a second line, e.g., the period or the source of the data.")
                .OptionalString(RenderChartArguments.HIGHLIGHT, "Optional: one entry of `x` to put in focus, e.g., the current year.")
                .Build(),
        },
    };

    public string Icon => AppIcons.CHAT_CHART;

    // The chart is drawn in the chat view, on the computer of the user:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Charts");

    public string GetDescription() => TA("Lets the AI show numbers right in its answer as a chart, such as a bar chart, a line chart, or a pie chart, together with a table of the data. The chart is drawn on your computer.");

    /// <inheritdoc />
    /// <remarks>
    /// Checks the chart like its run does, so that nobody confirms one which is refused anyway.
    /// </remarks>
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var chart = ReadChart(arguments);
        return ValueTask.FromResult<ToolCallDescription?>(new([new ToolCallSentence(TB("The AI wants to show the chart '{0}' in its answer."), [ToolCallValue.Of(chart.Title)])]));
    }

    public Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default) => Task.FromResult(Execute(arguments));

    /// <summary>
    /// Reads and checks the chart, and writes the result for the model.
    /// </summary>
    /// <exception cref="ArgumentException">The arguments are malformed, or the chart breaks a rule; the message lists every issue for the model.</exception>
    internal static ToolExecutionResult Execute(JsonElement arguments)
    {
        var spec = ReadChart(arguments);
        return new ToolExecutionResult
        {
            Chart = spec,
            JsonContent = new JsonObject
            {
                ["shown"] = true,
                ["type"] = spec.Type.ToString().ToLowerInvariant(),
                ["title"] = spec.Title,
                ["message"] = SHOWN_MESSAGE,
            },
        };
    }

    private static ChatChartSpec ReadChart(JsonElement arguments)
    {
        var validation = ChatChartValidator.Check(RenderChartArguments.Read(arguments));
        return validation.Spec ?? throw new ArgumentException($"The chart was not shown. Correct the following and call the tool again: {string.Join(" ", validation.Issues)}");
    }
}