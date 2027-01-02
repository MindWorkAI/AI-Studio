using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Filters the result of a tool which cannot filter it itself, see ToolResultFiltering.BY_HOST.
/// </summary>
/// <remarks>
/// Such a tool, e.g., one a plugin defines, does not tell which of its fields came from where, so
/// every text counts as written by others: the text content, every string value of the JSON
/// content, and the title of every source. Property names and numbers stay as they are; the
/// bibliographic references of the sources are dropped, since nobody filtered them.<br/><br/>
/// The result is shortened first and filtered afterward, as every tool of the app does it: only what
/// reaches the model needs checking, and a service can answer with far more than a model should
/// read. All texts of one call go to the runtime in one request and are reported as one source,
/// named after the tool.
/// </remarks>
internal static class ToolResultHostFilter
{
    /// <summary>
    /// How many characters of the text content, and how many of all string values of the JSON content together, reach the model.
    /// </summary>
    /// <remarks>
    /// As many as Search Confluence returns of a page. The budget of all results of one answer
    /// stays ToolSelectionRules.MAX_TOOL_RESULT_CHARACTERS.
    /// </remarks>
    public const int MAX_CONTENT_CHARACTERS = 30_000;

    /// <summary>
    /// How many characters of the message of an error reach the model.
    /// </summary>
    public const int MAX_ERROR_CHARACTERS = 2_000;

    /// <summary>
    /// What stands where a text was cut.
    /// </summary>
    public const string TRUNCATION_MARKER = "[Truncated by AI Studio]";

    /// <summary>
    /// Shortens and filters the result of one call.
    /// </summary>
    /// <param name="result">What the tool returned.</param>
    /// <param name="toolName">The display name of the tool, for the report shown to the user.</param>
    /// <param name="guard">The filter.</param>
    /// <param name="reportingScope">The action of the call.</param>
    /// <returns>A new result with the shortened and filtered texts, without attachments and bibliographic references; everything else stays as the tool returned it.</returns>
    public static async Task<ToolExecutionResult> FilterAsync(ToolExecutionResult result, string toolName, PromptInjectionGuardService guard, PromptInjectionReportingScope reportingScope)
    {
        var textContent = result.TextContent is null ? null : Truncate(result.TextContent, MAX_CONTENT_CHARACTERS);
        var jsonTexts = new List<string>();
        JsonStringValues.Collect(result.JsonContent, jsonTexts);
        TruncateTogether(jsonTexts, MAX_CONTENT_CHARACTERS);

        //
        // One list in a fixed order: the text content if there is one, then the string values of
        // the JSON content in document order, then the titles of the sources:
        //
        var source = PromptInjectionSource.ToolResult(toolName);
        var texts = new List<PromptInjectionText>(jsonTexts.Count + result.Sources.Count + 1);
        if (textContent is not null)
            texts.Add(new(textContent, source));

        texts.AddRange(jsonTexts.Select(text => new PromptInjectionText(text, source)));
        texts.AddRange(result.Sources.Select(resultSource => new PromptInjectionText(resultSource.Title, source)));

        var filtered = await guard.SanitizeAsync(texts, reportingScope);
        var next = 0;
        if (textContent is not null)
            textContent = filtered[next++];

        var jsonContent = JsonStringValues.Replace(result.JsonContent, () => filtered[next++]);

        // A bibliographic reference holds many more texts of others, and no tool which needs this filter has one so far:
        var sources = result.Sources.Select(resultSource => resultSource with { Title = filtered[next++], Reference = null }).ToList();

        //
        // Every property of ToolExecutionResult, see its remarks, but the attachments: the filter never
        // saw their text, so ToolExecutor.DiscardAttachments drops them before. Such a tool loads no
        // other tools either.
        //
        return new ToolExecutionResult
        {
            TextContent = textContent,
            JsonContent = jsonContent,
            Sources = sources,
            Passages = result.Passages,
            RequiredProviderConfidence = result.RequiredProviderConfidence,
            RequiredDataSecurity = result.RequiredDataSecurity,
            RequiredOutboundDataRestriction = result.RequiredOutboundDataRestriction,
            WebAddressesCountAsGiven = result.WebAddressesCountAsGiven,
            WebAddressesFromTools = result.WebAddressesFromTools,
            WrittenFiles = result.WrittenFiles,
            MailboxChangeIds = result.MailboxChangeIds,
            KnownFileContents = result.KnownFileContents,
            ComputedFormulas = result.ComputedFormulas,
            StoredResults = result.StoredResults,
        };
    }

    /// <summary>
    /// Shortens and filters the message of an error the tool threw.
    /// </summary>
    /// <remarks>
    /// The message may quote what a service answered, so it is filtered like a result. The original
    /// stays in the log only.
    /// </remarks>
    /// <param name="message">The message of the error.</param>
    /// <param name="toolName">The display name of the tool, for the report shown to the user.</param>
    /// <param name="guard">The filter.</param>
    /// <param name="reportingScope">The action of the call.</param>
    /// <returns>The shortened and filtered message.</returns>
    public static Task<string> FilterMessageAsync(string message, string toolName, PromptInjectionGuardService guard, PromptInjectionReportingScope reportingScope) =>
        guard.SanitizeAsync(Truncate(message, MAX_ERROR_CHARACTERS), PromptInjectionSource.ToolResult(toolName), reportingScope);

    /// <summary>
    /// Cuts a text to at most the given number of characters, the marker included, without splitting a character beyond the BMP.
    /// </summary>
    private static string Truncate(string text, int maxCharacters)
    {
        if (text.Length <= maxCharacters)
            return text;

        var cut = maxCharacters - TRUNCATION_MARKER.Length - 1;
        if (cut <= 0)
            return TRUNCATION_MARKER;

        // Never keep the first half of a surrogate pair without its second half:
        if (char.IsHighSurrogate(text[cut - 1]))
            cut--;

        return $"{text[..cut]}\n{TRUNCATION_MARKER}";
    }

    /// <summary>
    /// Shortens texts which share one budget, in their order.
    /// </summary>
    /// <remarks>
    /// The text which exceeds the budget is cut, and every text after it becomes empty. The texts
    /// keep their places, so the JSON keeps the structure the tool returned.
    /// </remarks>
    private static void TruncateTogether(List<string> texts, int maxCharacters)
    {
        var remaining = maxCharacters;
        for (var index = 0; index < texts.Count; index++)
        {
            if (remaining <= 0)
            {
                texts[index] = string.Empty;
                continue;
            }

            if (texts[index].Length > remaining)
                texts[index] = Truncate(texts[index], remaining);

            remaining -= texts[index].Length;
        }
    }
}