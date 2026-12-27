using AIStudio.Tools.Security;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Filters prompt injections out of what a stored calculation result says besides its numbers.
/// </summary>
/// <remarks>
/// AI Studio wrote the file from what a tool computed, but a chat which somebody imports brings its results along, and a
/// stranger may have written into them whatever they liked.
/// </remarks>
public static class StoredResultTexts
{
    /// <summary>
    /// What numbers and their arithmetic consist of, also in scientific notation and with an imaginary part.
    /// </summary>
    private const string CHARACTERS_OF_NUMBERS = "0123456789.+-*/^() eEi";

    /// <summary>
    /// Filters texts of a stored result, such as its exact entries or its condition.
    /// </summary>
    /// <param name="texts">The texts. A plain number goes past the filter, since it says nothing to a model.</param>
    /// <param name="result">The result, which the user hears about when something was removed.</param>
    /// <param name="guardService">The filter.</param>
    /// <param name="reportingScope">The action the texts are read for.</param>
    /// <returns>The texts for the model, in their order.</returns>
    public static async Task<IReadOnlyList<string>> SanitizeAsync(IReadOnlyList<string> texts, StoredCalculationResult result, PromptInjectionGuardService guardService, PromptInjectionReportingScope? reportingScope)
    {
        var positions = Enumerable.Range(0, texts.Count).Where(position => texts[position].Any(character => !CHARACTERS_OF_NUMBERS.Contains(character))).ToList();
        if (positions.Count == 0)
            return texts;

        var source = PromptInjectionSource.FileContent($"{result.Id}{CalculationResultFile.EXTENSION}");
        var filtered = await guardService.SanitizeAsync([..positions.Select(position => new PromptInjectionText(texts[position], source))], reportingScope);
        string[] sanitized = [..texts];
        for (var index = 0; index < positions.Count; index++)
            sanitized[positions[index]] = filtered[index];

        return sanitized;
    }
}