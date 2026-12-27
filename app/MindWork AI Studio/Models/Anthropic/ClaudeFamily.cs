using AIStudio.Models.Matching;

using static AIStudio.Provider.Capability;

namespace AIStudio.Models.Anthropic;

/// <summary>
/// Claude, all of it: the 3.x models, the 4.x models, and the 5 line.
/// </summary>
/// <remarks>
/// One family, because every Claude is the same shape and always has been -- text and images in,
/// text out, tool calling, one API. What each generation adds to that is a single sentence about
/// thinking, and the rules below are almost nothing but those sentences.
///
/// The first rule is the family's own fallback, and it is a statement rather than an accident: a
/// Claude nobody has written a rule for yet is still a Claude, and every one of them so far reads
/// images and calls tools. It answers for whole name parts, so every rule bound to the start of a
/// name beats it, whatever their lengths -- which is what lets it sit first and mean "unless".
///
/// The one thing no rule below states is how many images a Claude takes. Anthropic ties that number
/// to the context window instead of to the model, so it is worked out afterwards rather than written
/// on every line which sets a window.
/// </remarks>
public sealed class ClaudeFamily : ModelFamily
{
    /// <summary>
    /// The window every Claude has unless its own rule states the larger one.
    /// </summary>
    private const int STANDARD_WINDOW = 200_000;

    /// <summary>
    /// The window of the Claude models which read a million tokens.
    /// </summary>
    private const int LARGE_WINDOW = 1_000_000;

    /// <summary>
    /// How many images one request may carry when the model has the standard window.
    /// </summary>
    private const int IMAGES_PER_REQUEST_STANDARD_WINDOW = 100;

    /// <summary>
    /// How many images one request may carry for every other Claude.
    /// </summary>
    private const int IMAGES_PER_REQUEST_OTHERWISE = 600;

    /// <summary>
    /// How many tools of one request may be strict up to version 5.5.
    /// </summary>
    private const int STRICT_TOOLS_UP_TO_5_5 = 20;

    /// <summary>
    /// How many optional parameters all strict tools of one request may have up to version 5.5.
    /// </summary>
    private const int OPTIONAL_PARAMETERS_UP_TO_5_5 = 24;

    /// <summary>
    /// How many parameters with a union type all strict tools of one request may have up to version 5.5.
    /// </summary>
    private const int UNION_PARAMETERS_UP_TO_5_5 = 16;

    /// <summary>
    /// How many tools of one request may be strict after version 5.5.
    /// </summary>
    private const int STRICT_TOOLS_AFTER_5_5 = 256;

    /// <inheritdoc />
    public override ModelVendor Vendor => ModelVendor.ANTHROPIC;

    /// <inheritdoc />
    public override ModelSource Source => new("https://platform.claude.com/docs/en/build-with-claude/context-windows", new DateOnly(2026, 9, 12), "Capabilities ported unchanged from ProviderExtensions.Anthropic.cs: one shape for all of Claude, and one sentence per generation about how it thinks. The context window page names the models with a 1M window and says every other Claude has 200k.");

    /// <inheritdoc />
    public override IReadOnlyList<ModelSource> FurtherSources =>
    [
        new("https://platform.claude.com/docs/en/build-with-claude/vision", new DateOnly(2026, 9, 12), "The vision page gives the image limit as a rule rather than as a number per model: 100 images per request on the API for models with a 200k-token context window, 600 per request for all other models. The 20 it also names belongs to claude.ai, not to the API."),
        new("https://platform.claude.com/docs/en/build-with-claude/token-counting", new DateOnly(2026, 9, 12), "Anthropic publishes no tokenizer file at all; they count through the /v1/messages/count_tokens endpoint instead. The same page warns that Claude 4.7 and later use a newer tokenizer, on which the same text counts roughly 30 percent higher -- so AI Studio's built-in estimate is further off for those models than for the older ones."),
        new("https://platform.claude.com/docs/en/build-with-claude/thinking/reference/configuration", new DateOnly(2026, 12, 26), "A table of what each model does without a thinking field and with each type. Opus 5.5, Opus 5.6, and Sonnet 5.6 refuse to turn thinking off, just as Fable and Mythos do. Sonnet 5.5 refuses the type \"disabled\" as well, but takes \"between_tools\" instead, which turns off the thinking before the answer. Haiku 5.5 thinks by default and takes \"disabled\" up to high effort."),
        new("https://platform.claude.com/docs/en/models/overview", new DateOnly(2026, 12, 26), "The table of all models, to which the context window page refers for the numbers by now. Claude Haiku 5.5 has the 1M window, Claude Haiku 4.5 keeps 200k."),
        new("https://platform.claude.com/docs/en/build-with-claude/structured-outputs/earlier-models", new DateOnly(2026, 12, 26), "For Claude Mythos Preview and every model with a version number of 5.5 or lower, a request may hold 20 strict tools, 24 optional parameters, and 16 parameters with a union type, counted over all its strict tools. The version number decides, not the release: Claude Fable 5.2 has these limits as well."),
        new("https://platform.claude.com/docs/en/build-with-claude/structured-outputs/schema-rules", new DateOnly(2026, 12, 26), "For the models after version 5.5, the only number stated is 256 strict tools per request. A schema may still be too complex to compile, but the page gives no number for that."),
        new("https://platform.claude.com/docs/en/agents-and-tools/tool-use/tool-search-tool", new DateOnly(2026, 12, 27), "Deferred tools, and results of tools which refer to them, exist since Claude 4.5. The table of the page names Claude Haiku 4.5 and Claude Opus 4.5 as the oldest models; Claude Sonnet 4.5 is missing there, but the text says 4.5 and later.")
    ];

    /// <inheritdoc />
    /// <remarks>
    /// Anthropic states no image limit per model. They state a rule which reads off the context
    /// window, and this is that rule -- written once rather than repeated as a number on every line
    /// which sets a window. Two statements of one fact drift apart, and the way they drift here is
    /// silent: the next Claude with the larger window would quietly keep the smaller limit because
    /// somebody wrote one number and not the other.
    /// </remarks>
    public override ModelProfile Refine(in ModelId id, in ModelProfile selected)
    {
        if (!selected.Context.IsKnown)
            return selected;

        var perRequest = selected.Context.DefaultTokens is STANDARD_WINDOW ? IMAGES_PER_REQUEST_STANDARD_WINDOW : IMAGES_PER_REQUEST_OTHERWISE;
        return selected with { Images = new ImageLimits(null, perRequest) };
    }

    /// <inheritdoc />
    protected override void Declare(ModelFamilyBuilder builder)
    {
        //
        // 200k is the window of every Claude which is not named on the list of the 1M ones, which is
        // how Anthropic states it themselves: the page names the exceptions and says "other Claude
        // models" for the rest. So the fallback carries it, and the generations which got the larger
        // window say so one by one below.
        //
        // The limits of strict tools stand here as well, although Anthropic lifted most of them after
        // version 5.5: a request beyond them fails, while a tool which goes out without strict mode
        // still works. A Claude nobody has written a rule for yet is therefore safe with the tight ones.
        //
        // Such a Claude is a newer one, too, so it gets its further tools the way the newer ones do. They
        // refuse a request whose list of tools changed since they thought about it.
        //
        builder.Rule("claude").AsSegment()
            .Capabilities(TEXT_INPUT | MULTIPLE_IMAGE_INPUT | TEXT_OUTPUT | FUNCTION_CALLING)
            .Apis(CHAT_COMPLETION_API)
            .ContextWindow(STANDARD_WINDOW)
            .Tokenizer(TokenizerKind.PROVIDER_API, "/v1/messages/count_tokens")
            .StrictTools(STRICT_TOOLS_UP_TO_5_5, OPTIONAL_PARAMETERS_UP_TO_5_5, UNION_PARAMETERS_UP_TO_5_5)
            .ToolLoading(ToolLoading.DEFERRED_TOOLS);

        //
        // The 3.x models have the shape above, but they know no deferred tools yet. Only 3.7 differs
        // from the others, by being the first Claude which could be asked to think.
        //
        builder.Rule("claude-3").AsPrefix().InheritsFrom("claude")
            .ToolLoading(ToolLoading.TOOL_LIST);

        builder.Rule("claude-3-7").AsPrefix().InheritsFrom("claude-3")
            .Reasoning(ReasoningSupport.OPTIONAL);

        // The 4.x models think when a thinking budget is given, and not otherwise:
        builder.Rule("claude-opus-4").AsPrefix().InheritsFrom("claude")
            .Reasoning(ReasoningSupport.OPTIONAL)
            .ToolLoading(ToolLoading.TOOL_LIST);

        builder.Rule("claude-sonnet-4").AsPrefix().InheritsFrom("claude-opus-4");

        // From 4.5 on, Claude knows deferred tools:
        builder.Rule("claude-opus-4-5").AsPrefix().InheritsFrom("claude-opus-4")
            .ToolLoading(ToolLoading.DEFERRED_TOOLS);

        builder.Rule("claude-sonnet-4-5").AsPrefix().InheritsFrom("claude-opus-4-5");
        builder.Rule("claude-haiku-4-5").AsPrefix().InheritsFrom("claude-opus-4-5");

        //
        // Where the window grew inside the 4 line. These rules say nothing but the number: Opus 4.6
        // through 4.8 and Sonnet 4.6 have the 1M window, while the 4.0, 4.1 and 4.5 models of the
        // same prefixes keep the 200k they were released with.
        //
        builder.Rule("claude-opus-4-6").AsPrefix().InheritsFrom("claude-opus-4-5").ContextWindow(LARGE_WINDOW);
        builder.Rule("claude-opus-4-7").AsPrefix().InheritsFrom("claude-opus-4-5").ContextWindow(LARGE_WINDOW);
        builder.Rule("claude-opus-4-8").AsPrefix().InheritsFrom("claude-opus-4-5").ContextWindow(LARGE_WINDOW);
        builder.Rule("claude-sonnet-4-6").AsPrefix().InheritsFrom("claude-opus-4-5").ContextWindow(LARGE_WINDOW);

        // Opus 5, Sonnet 5, and Haiku 5.5 think adaptively unless thinking is turned off:
        builder.Rule("claude-opus-5").AsPrefix().InheritsFrom("claude")
            .Reasoning(ReasoningSupport.ON_BY_DEFAULT)
            .ContextWindow(LARGE_WINDOW);

        builder.Rule("claude-sonnet-5").AsPrefix().InheritsFrom("claude-opus-5");

        builder.Rule("claude-haiku-5-5").AsPrefix().InheritsFrom("claude-opus-5");

        //
        // From Opus 5.5 on, there is no switch for it any more. Sonnet 5.5 is not named here, because it
        // still has one, although under another name than the models before it.
        //
        builder.Rule("claude-opus-5-5").AsPrefix().InheritsFrom("claude-opus-5")
            .Reasoning(ReasoningSupport.ALWAYS);

        // From 5.6 on, only the number of strict tools is limited:
        builder.Rule("claude-opus-5-6").AsPrefix().InheritsFrom("claude-opus-5-5")
            .StrictTools(STRICT_TOOLS_AFTER_5_5);

        builder.Rule("claude-sonnet-5-6").AsPrefix().InheritsFrom("claude-opus-5-6");

        // Fable 5 and Mythos 5 always think, and there is no switch for it:
        builder.Rule("claude-fable-5").AsPrefix().InheritsFrom("claude")
            .Reasoning(ReasoningSupport.ALWAYS)
            .ContextWindow(LARGE_WINDOW);

        builder.Rule("claude-mythos-5").AsPrefix().InheritsFrom("claude-fable-5");
    }
}