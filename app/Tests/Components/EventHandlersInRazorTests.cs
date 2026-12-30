using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks that Razor recognizes every event handler which a component writes as an attribute, such as @onpointerup.
/// </summary>
/// <remarks>
/// Razor knows these attributes only where the namespace Microsoft.AspNetCore.Components.Web is imported. Without it,
/// the build passes all the same, the attribute goes into the page under its literal name, and nothing ever calls
/// the handler. A global using of the project does not count for Razor.
/// </remarks>
[TestFixture]
public sealed partial class EventHandlersInRazorTests
{
    [TestCase("""<span @onpointerup="@this.Close">Open</span>""", ExpectedResult = "1: @onpointerup")]
    [TestCase("""
              @using Microsoft.AspNetCore.Components.Web
              <span @onpointerup="@this.Close">Open</span>
              """, ExpectedResult = "")]
    [TestCase("""
              @* It needs @using Microsoft.AspNetCore.Components.Web *@
              <div
                  @onclick:stopPropagation="true"
                  @onkeydown="@this.Close">
              </div>
              """, ExpectedResult = "3: @onclick:stopPropagation | 4: @onkeydown")]
    [TestCase("""
              @* Never write <div @onclick="@this.Close"> here. *@
              <MudButton OnClick="@this.Close">Close</MudButton>
              """, ExpectedResult = "")]
    public string AnEventHandlerNeedsTheNamespaceWhichDefinesIt(string razor) => string.Join(" | ", UnknownEventHandlers(razor, false));

    [Test]
    public void RazorRecognizesEveryEventHandler()
    {
        var appDirectory = AppSourceDirectory();
        var files = 0;
        var issues = new List<string>();
        foreach (var file in RazorFiles(appDirectory))
        {
            files++;
            issues.AddRange(UnknownEventHandlers(File.ReadAllText(file), IsImportedAbove(appDirectory, file)).Select(issue => $"{Path.GetRelativePath(appDirectory, file)}:{issue}"));
        }

        Assert.That(files, Is.GreaterThan(200), "The test found too few Razor files, so it probably looks in the wrong place.");
        Assert.That(issues, Is.Empty, $"Nothing ever calls these event handlers. Add '@using Microsoft.AspNetCore.Components.Web' to their files, as in ConfigurationSlider.razor:\n{string.Join('\n', issues)}");
    }

    /// <summary>
    /// Finds the event handlers which Razor takes for plain attributes.
    /// </summary>
    /// <param name="razor">The source of the component.</param>
    /// <param name="isImported">Whether an _Imports.razor brings the namespace along.</param>
    private static IEnumerable<string> UnknownEventHandlers(string razor, bool isImported)
    {
        // A comment keeps its line breaks, so that the numbers of the lines after it stay right:
        var source = CommentRegex().Replace(razor, static comment => new string('\n', comment.Value.Count(static character => character == '\n')));
        if (isImported || NamespaceRegex().IsMatch(source))
            return [];

        return EventHandlerRegex().Matches(source).Select(handler => $"{source[..handler.Groups["name"].Index].Count(static character => character == '\n') + 1}: {handler.Groups["name"].Value}");
    }

    /// <summary>
    /// Whether an _Imports.razor in the folder of a component, or in one above it, imports the namespace.
    /// </summary>
    private static bool IsImportedAbove(string appDirectory, string file)
    {
        for (var directory = Path.GetDirectoryName(file); directory is not null && directory.StartsWith(appDirectory, StringComparison.Ordinal); directory = Path.GetDirectoryName(directory))
        {
            var imports = Path.Combine(directory, "_Imports.razor");
            if (File.Exists(imports) && NamespaceRegex().IsMatch(CommentRegex().Replace(File.ReadAllText(imports), string.Empty)))
                return true;
        }

        return false;
    }

    private static IEnumerable<string> RazorFiles(string appDirectory) => Directory.EnumerateFiles(appDirectory, "*.razor", SearchOption.AllDirectories)
        .Where(path => Path.GetRelativePath(appDirectory, path).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj" or "wwwroot"));

    [GeneratedRegex(@"@\*.*?\*@", RegexOptions.Singleline)]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"^\s*@using\s+Microsoft\.AspNetCore\.Components\.Web\s*;?\s*$", RegexOptions.Multiline)]
    private static partial Regex NamespaceRegex();

    [GeneratedRegex(@"\s(?<name>@on[a-z]+(:[A-Za-z]+)?)\s*=")]
    private static partial Regex EventHandlerRegex();

    private static string AppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "MindWork AI Studio"));
}