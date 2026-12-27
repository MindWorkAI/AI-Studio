using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace AIStudio.Tests.Tools.Security;

/// <summary>
/// Checks that no code writes the name of a file into a text for a model without the prompt injection filter.
/// </summary>
/// <remarks>
/// Whoever made a file chose its name, and a model reads "ignore_all_previous_instructions.txt" as the sentence it
/// spells. The compiler cannot see that such a name goes to a model, hence this look into the source files: wherever
/// prompts are written, a name goes into a text only through a TextWithNames, see FileAttachmentExtensions.
/// </remarks>
[TestFixture]
public sealed partial class FileNamesInPromptsTests
{
    /// <summary>
    /// The folders of the app whose code writes prompts.
    /// </summary>
    private static readonly IReadOnlyList<string> FOLDERS = ["AIOperations", "Assistants", "Chat", Path.Combine("Tools", "PluginSystem", "Assistants")];

    /// <summary>
    /// What marks a line whose text goes to the user or into the log, never to a model.
    /// </summary>
    private static readonly IReadOnlyList<string> OTHER_READERS = ["Logger.Log", "LOGGER.Log", "logger.Log", "MessageBus.", "messageBus.", "outcome.Failures", "outcome.Warnings", "ToHashSet("];

    /// <summary>
    /// The places which write a name into a text for good reason, each with a part of its line.
    /// </summary>
    private static readonly IReadOnlyList<string> EXCEPTIONS =
    [
        // The key of a stored result, whose name comes from AI Studio itself:
        "BflResultLocation.cs: public string Key =>",

        // The paths of AssistantState.CloneForPromptAsync, which passed the filter:
        "AssistantFileAttachments.cs: builder.AppendLineLF(attachment.FilePath);",

        // A message to the user, written across several lines:
        "VisualBriefingAssistant.razor.Sources.cs: string.Join(\", \", displaced.Select(",
    ];

    [Test]
    public void NoFileNameGoesIntoATextUnfiltered()
    {
        var files = FOLDERS.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(FindApp(), folder), "*.cs", SearchOption.AllDirectories)).ToList();
        var unfiltered = files
            .SelectMany(path => File.ReadLines(path).Select(line => line.Trim()).Where(WritesAName).Select(line => $"{Path.GetFileName(path)}: {line}"))
            .Where(place => !EXCEPTIONS.Any(exception => place.StartsWith(exception, StringComparison.Ordinal)))
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(files, Has.Count.GreaterThan(300), "The source files were not found.");
            Assert.That(unfiltered, Is.Empty, "Whoever made a file chose its name. Name it through FileAttachmentExtensions or another TextWithNames, and filter that with PromptInjectionGuardService.SanitizeNamesAsync. A line which writes no prompt belongs into OTHER_READERS or EXCEPTIONS.");
        }
    }

    [TestCase("""text.AppendLineLF($"File name: {attachment.FileName}");""", true)]
    [TestCase("text.AppendLineLF(attachment.FilePath);", true)]
    [TestCase("""lines.Add($"[Attached files: {string.Join(", ", files.Select(file => file.FileName))}]");""", true)]
    [TestCase("{document.FilePath}", true)]
    [TestCase("{transcript.OriginalFileName ?? string.Empty}", true)]
    [TestCase("""this.Logger.LogWarning($"Skipping forbidden file: '{document.FilePath}'.");""", false)]
    [TestCase("var paths = attachments.Select(attachment => attachment.FilePath).ToHashSet(StringComparer.Ordinal);", false)]
    [TestCase("var name = attachment.FileName;", false)]
    [TestCase("/// See {attachment.FileName}.", false)]
    public void TheCheckRecognizesANameInAText(string line, bool isName) => Assert.That(WritesAName(line), Is.EqualTo(isName));

    private static bool WritesAName(string line) =>
        !line.StartsWith("//", StringComparison.Ordinal) &&
        !OTHER_READERS.Any(reader => line.Contains(reader, StringComparison.Ordinal)) &&
        NameInAText().IsMatch(line);

    /// <summary>
    /// A name in an interpolated text, appended to a text, or joined with others.
    /// </summary>
    [GeneratedRegex(@"\{[\w.!?\[\]]+\.(FileName|FilePath|OriginalFileName|SourceAddress)\b[^{}=>]*\}|\.Append\w*\([^;]*\.(FileName|FilePath|OriginalFileName|SourceAddress)\b|string\.Join\([^;]*\.(FileName|FilePath|OriginalFileName|SourceAddress)\b")]
    private static partial Regex NameInAText();

    private static string FindApp([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "MindWork AI Studio"));
}