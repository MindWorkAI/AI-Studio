using System.Globalization;

using AIStudio.Assistants.BeyondFactsLab;
using AIStudio.Assistants.I18N;
using AIStudio.Assistants.PromptOptimizer;
using AIStudio.Tools;
using AIStudio.Tools.Services;

namespace AIStudio.TrimSmokeTest;

/// <summary>
/// Reads the files which come with AI Studio the way a release reads them.
/// </summary>
/// <remarks>
/// A development build reads these files from the disk, see AppResources, and so do the tests of the app. Only this
/// program runs a release build, which reads them from the files embedded into the app. A file which the manifest names
/// but the app does not carry, or which the app reads but does not embed, would otherwise show up only after the
/// release: the value deck of the BeyondFacts Lab once went missing that way, see EmbeddedFileWalker.
/// </remarks>
public static class ResourceChecks
{
    /// <summary>
    /// Returns a description of every file which a release cannot read.
    /// </summary>
    /// <returns>One line per failure, naming the file and what went wrong.</returns>
    public static IReadOnlyList<string> FindFailures()
    {
        var failures = EmbeddedFileWalker.FindUnreadable(AppResources.EmbeddedFiles()).Select(path => $"The manifest names the embedded file '{path}', but the app does not carry it.").ToList();
        foreach (var language in BflValueDeck.LANGUAGES.Order(StringComparer.Ordinal))
            Expect(failures, $"the value deck of the BeyondFacts Lab in '{language}'", () => BflValueDeck.LoadAsync(CultureInfo.GetCultureInfo(language)));

        foreach (var path in BflPromptLibrary.AllPaths)
            Expect(failures, $"the prompt '{path}' of the BeyondFacts Lab", () => BflPromptLibrary.ReadBuiltInAsync(path));

        foreach (var path in AssistantPluginGenerationService.AllPaths.Append(AssistantPromptOptimizer.PROMPTING_GUIDELINE_PATH).Append(AssistantI18N.ALL_TEXTS_PATH))
            Expect(failures, $"the file '{path}'", () => ReadRequiredAsync(path));

        return failures;
    }

    /// <summary>
    /// Reads a file of the app through AppResources, which gives an empty text for a file the app lacks.
    /// </summary>
    /// <param name="path">The file, relative to the project folder.</param>
    /// <returns>The text of the file.</returns>
    /// <exception cref="FileNotFoundException">The app comes without the file, or the file is empty.</exception>
    private static async Task<string> ReadRequiredAsync(string path)
    {
        var text = await AppResources.ReadTextAsync(path);
        return text.Length > 0 ? text : throw new FileNotFoundException("The app comes without the file, or the file is empty.", path);
    }

    /// <summary>
    /// Reads a file and notes a failure when that does not work.
    /// </summary>
    /// <param name="failures">Where to add a failure.</param>
    /// <param name="what">What gets read, completing "A release cannot read ...".</param>
    /// <param name="read">Reads the file the way the app does, and throws when that does not work.</param>
    private static void Expect<T>(List<string> failures, string what, Func<Task<T>> read)
    {
        try
        {
            read().GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            var cause = exception.GetBaseException();
            failures.Add($"A release cannot read {what}: {cause.GetType().Name}: {cause.Message}");
        }
    }
}