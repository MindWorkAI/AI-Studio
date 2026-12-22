using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

using AIStudio.Tests.Components;

namespace AIStudio.Tests.Design;

/// <summary>
/// Checks the rules of documentation/Design.md which a machine can check.
/// </summary>
/// <remarks>
/// <para>
/// The rules on text sizes (T1), alerts (F2), the motion of work going on (I8), justified text (W7), tooltips (W8),
/// the colors of buttons (C7), and named colors (C8) are checked in the chat view: the chat page and every component
/// of the app which it renders, directly or through others. Views which lay out what a model wrote, such as the
/// result of a SWOT analysis, are content and keep their own styles, as the Markdown of an answer does; see "Scope"
/// in Design.md. The rest of the app follows once it is redesigned.
/// </para>
/// <para>
/// Places which broke a rule before it was checked are listed in KNOWN_BREAKS, with their count. A new break fails
/// the test, and so does a count which became smaller, so that the list only shrinks. Never add a place to it: keep
/// the rule, change the rule with its reason, or agree an exception with the developer.
/// </para>
/// <para>
/// An agreed exception is a comment "Design exception &lt;ID&gt;: &lt;reason&gt;". It covers the lines from where
/// it starts to the next comment of its file, and Design.md lists it under "Exceptions"; the test checks both.
/// </para>
/// </remarks>
[TestFixture]
public sealed partial class DesignRulesTests
{
    private const string CHAT_PAGE = "Chat";

    private const string TOOL_CONFIRMATION = "12a5, the confirmation of tool calls";
    private const string COMPOSER = "the commits of the composer";
    private const string NOT_PLANNED = "not planned yet";

    /// <summary>
    /// The views which lay out what a model wrote; they are content, not part of the chat view.
    /// </summary>
    private static readonly HashSet<string> CONTENT_VIEWS = ["SwotAnalysisResultView", "SwotMatrixFindings", "SwotQuadrantGrid"];

    /// <summary>
    /// The places which broke a rule before it was checked. The list only shrinks.
    /// </summary>
    private static readonly KnownDesignBreak[] KNOWN_BREAKS =
    [
        new("Chat/ContentBlockComponent.razor.css", "C8", 2, NOT_PLANNED),
        new("Components/AttachDocuments.razor", "C7", 1, COMPOSER),
        new("Components/ChatComponent.razor", "C8", 1, COMPOSER),
        new("Components/ChatSearchFolderSelection.razor", "W7", 1, NOT_PLANNED),
        new("Components/ConfidenceInfo.razor", "T1", 1, NOT_PLANNED),
        new("Components/ConfidenceInfo.razor", "W7", 1, NOT_PLANNED),
        new("Components/DataSourceSelection.razor", "T1", 2, NOT_PLANNED),
        new("Components/DataSourceSelection.razor", "W7", 7, NOT_PLANNED),
        new("Components/HelpTooltip.razor.css", "W7", 2, NOT_PLANNED),
        new("Components/MediaTranscriptionStatus.razor", "I8", 2, COMPOSER),
        new("Components/SourcesList.razor", "T1", 1, NOT_PLANNED),
        new("Components/ToolApprovalNotices.razor", "F2", 1, TOOL_CONFIRMATION),
        new("Components/ToolCallApproval.razor", "F2", 1, TOOL_CONFIRMATION),
        new("Components/ToolCallApproval.razor", "W7", 1, TOOL_CONFIRMATION),
        new("Components/ToolCallDescriptionView.razor", "W7", 3, TOOL_CONFIRMATION),
        new("Components/ToolsAndDataPanel.razor", "F2", 1, NOT_PLANNED),
        new("Components/ToolsAndDataPanel.razor", "T1", 1, NOT_PLANNED),
        new("Components/ToolsAndDataPanel.razor", "W7", 2, NOT_PLANNED),
        new("Components/WorkspaceSearchField.razor", "I8", 1, NOT_PLANNED),
    ];

    [TestCase("Sample.razor", """<MudText Typo="Typo.h5">Title</MudText>""", ExpectedResult = "T1:1")]
    [TestCase("Sample.razor", """<MudText Typo="Typo.body2">Details</MudText>""", ExpectedResult = "")]
    [TestCase("Sample.razor", """@* Typo.h5 was the size of the title. *@""", ExpectedResult = "")]
    [TestCase("Sample.razor.cs", """var typo = Typo.subtitle1;""", ExpectedResult = "T1:1")]
    [TestCase("Sample.razor", """<MudAlert Severity="Severity.Info">Note</MudAlert>""", ExpectedResult = "F2:1")]
    [TestCase("Sample.razor", """<MudProgressCircular Indeterminate="@true"/>""", ExpectedResult = "I8:1")]
    [TestCase("Sample.razor", """<MudProgressLinear Indeterminate="@true"/>""", ExpectedResult = "I8:1")]
    [TestCase("Sample.razor", """<MudProgressLinear Value="@this.Confidence"/>""", ExpectedResult = "")]
    [TestCase("Sample.razor", """<MudJustifiedText Typo="Typo.body2">Text</MudJustifiedText>""", ExpectedResult = "W7:1")]
    [TestCase("Sample.razor", """<span title="@T("Name")">Name</span>""", ExpectedResult = "W8:1")]
    [TestCase("Sample.razor", """<MudTooltip Text="@T("Name")"><span>Name</span></MudTooltip>""", ExpectedResult = "")]
    [TestCase("Sample.razor", """
                              <MudIconButton Icon="@AppIcons.EDIT"
                                             OnClick="@(() => this.Edit(a > b))"
                                             Color="Color.Warning"/>
                              """, ExpectedResult = "C7:1")]
    [TestCase("Sample.razor", """<MudButton Color="Color.Error" OnClick="@this.Delete">Delete</MudButton>""", ExpectedResult = "")]
    [TestCase("Sample.razor", """<div style="border-color: lightgrey; gap: 2px;">""", ExpectedResult = "C8:1")]
    [TestCase("Sample.razor.css", """
                                  .row {
                                      color: #ffffff;
                                  }
                                  """, ExpectedResult = "C8:2")]
    [TestCase("Sample.razor.css", """.row { color: var(--mud-palette-text-secondary); white-space: nowrap; box-shadow: 0 0 1px rgba(var(--mud-palette-primary-rgb), 0.3); }""", ExpectedResult = "")]
    [TestCase("Sample.razor.css", """.row { text-align: justify; }""", ExpectedResult = "W7:1")]
    [TestCase("Sample.razor.css", """
                                  /* A gray which reads calm; */
                                  .row:hover {
                                      background-color: rgba(0, 0, 0, 0.06);
                                  }
                                  """, ExpectedResult = "C8:3")]
    [TestCase("Sample.razor.css", """
                                  /* Design exception C8: no color of the palette fits. */
                                  .row {
                                      color: #eaf0f5;
                                  }

                                  .row.is-dark {
                                      color: #404757;
                                  }
                                  """, ExpectedResult = "")]
    [TestCase("Sample.razor.css", """
                                  /* Design exception C8: no color of the palette fits. */
                                  .row {
                                      color: #eaf0f5;
                                  }

                                  /* The badge. */
                                  .badge {
                                      color: #404757;
                                  }
                                  """, ExpectedResult = "C8:8")]
    [TestCase("Sample.razor.css", """
                                  /* Design exception C11: chosen for its look. */
                                  .sign {
                                      color: #f9a825;
                                  }
                                  """, ExpectedResult = "C8:3")]
    public string ABreakOfARuleIsFoundOnItsLine(string fileName, string source) => string.Join(" | ", Breaks(fileName, source).Select(hit => $"{hit.Rule}:{hit.Line}"));

    [Test]
    public void TheChatViewKeepsTheRulesWhichAMachineCanCheck()
    {
        var appDirectory = AppSourceDirectory();
        var files = ChatViewFiles(appDirectory);
        Assert.That(files.Select(path => Path.GetFileName(path)), Does.Contain("ChatComponent.razor").And.Contain("ContentBlockComponent.razor").And.Contain("Workspaces.razor"), "The test misses components of the chat view, so it probably misreads the Razor files.");

        var found = files.SelectMany(path => Breaks(path, File.ReadAllText(path)).Select(hit => (File: Relative(appDirectory, path), hit.Rule, hit.Line))).ToList();
        var issues = new List<string>();
        foreach (var group in found.GroupBy(hit => (hit.File, hit.Rule)))
        {
            var known = KNOWN_BREAKS.FirstOrDefault(entry => entry.File == group.Key.File && entry.Rule == group.Key.Rule)?.Count ?? 0;
            if (group.Count() > known)
                issues.Add($"{group.Key.File} breaks {group.Key.Rule} on lines {string.Join(", ", group.Select(hit => hit.Line))}, of which {known} are known.");
        }

        foreach (var entry in KNOWN_BREAKS)
        {
            var count = found.Count(hit => hit.File == entry.File && hit.Rule == entry.Rule);
            if (count < entry.Count)
                issues.Add(count == 0
                    ? $"{entry.File} keeps {entry.Rule} now: remove its entry from KNOWN_BREAKS."
                    : $"{entry.File} breaks {entry.Rule} only {count} times now: lower its count in KNOWN_BREAKS to {count}.");
        }

        Assert.That(issues, Is.Empty, $"Keep the rules of documentation/Design.md, change a rule there with its reason, or mark an agreed exception with the comment \"Design exception <ID>: <reason>\" and list it in Design.md:\n{string.Join('\n', issues)}");
    }

    [Test]
    public void EveryExceptionIsMarkedAtTheCodeAndListedInTheDesignRules()
    {
        var appDirectory = AppSourceDirectory();
        var design = File.ReadAllText(DesignDocument());
        var listed = ListedExceptions(design);
        Assert.That(listed, Is.Not.Empty, "The test found no exception in Design.md, so it probably misreads its table.");

        var issues = new List<string>();
        var marked = new HashSet<(string Rule, string? File)>();
        foreach (var path in SourceFiles(appDirectory, ".razor", ".cs", ".css", ".js"))
        {
            var source = File.ReadAllText(path);
            if (!source.Contains("Design exception", StringComparison.Ordinal))
                continue;

            foreach (Match marker in MarkerRegex().Matches(source))
            {
                var rule = marker.Groups["rule"].Value;
                var place = $"{Relative(appDirectory, path)}:{LineOf(source, marker.Index)}";
                if (!marker.Groups["reason"].Success)
                    issues.Add($"{place} marks an exception of {rule} without its reason.");

                if (!design.Contains($"**{rule} ", StringComparison.Ordinal))
                    issues.Add($"{place} marks an exception of {rule}, a rule which Design.md does not have.");

                marked.Add((rule, Path.GetFileName(path)));
            }
        }

        issues.AddRange(listed.Where(exception => exception.File is null).Select(exception => $"Design.md lists an exception of {exception.Rule} without its file, such as `app.css`."));
        issues.AddRange(marked.Except(listed).Select(exception => $"{exception.File} marks an exception of {exception.Rule}, which Design.md does not list under \"Exceptions\"."));
        issues.AddRange(listed.Where(exception => exception.File is not null).Except(marked).Select(exception => $"Design.md lists an exception of {exception.Rule} in {exception.File}, which the file does not mark with \"Design exception {exception.Rule}: <reason>\"."));
        Assert.That(issues, Is.Empty, string.Join('\n', issues));
    }

    /// <summary>
    /// Finds the breaks of the rules in one file of the chat view, apart from those an exception covers.
    /// </summary>
    private static List<(string Rule, int Line)> Breaks(string path, string source)
    {
        var (code, comments) = WithoutComments(source, path);
        var found = new List<(string Rule, int Index)>();
        if (path.EndsWith(".razor", StringComparison.Ordinal))
        {
            found.AddRange(TypoRegex().Matches(code).Select(match => ("T1", match.Index)));
            found.AddRange(AlertRegex().Matches(code).Select(match => ("F2", match.Index)));
            found.AddRange(JustifiedRegex().Matches(code).Select(match => ("W7", match.Index)));
            found.AddRange(TitleAttributeRegex().Matches(code).Select(match => ("W8", match.Index)));
            foreach (Match progress in ProgressRegex().Matches(code))
            {
                var tag = code[progress.Index..(RazorMarkup.TagEnd(code, progress.Index + progress.Length) + 1)];
                if (progress.Groups["kind"].Value == "Circular" || IndeterminateRegex().IsMatch(tag))
                    found.Add(("I8", progress.Index));
            }

            foreach (Match button in ButtonRegex().Matches(code))
            {
                var tag = code[button.Index..(RazorMarkup.TagEnd(code, button.Index + button.Length) + 1)];
                if (ButtonColorRegex().IsMatch(tag))
                    found.Add(("C7", button.Index));
            }

            foreach (Match style in StyleAttributeRegex().Matches(code))
            {
                var value = style.Groups["style"];
                found.AddRange(DeclarationBreaks(value.Value).Select(hit => (hit.Rule, value.Index + hit.Index)));
            }
        }
        else if (path.EndsWith(".cs", StringComparison.Ordinal))
            found.AddRange(TypoRegex().Matches(code).Select(match => ("T1", match.Index)));
        else if (path.EndsWith(".css", StringComparison.Ordinal))
            found.AddRange(DeclarationBreaks(code));

        return found
            .Select(hit => (hit.Rule, Line: LineOf(code, hit.Index)))
            .Where(hit => !IsCovered(hit, comments))
            .OrderBy(hit => hit.Line)
            .ThenBy(hit => hit.Rule, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Finds justified text and colors which are not named, in the declarations of CSS.
    /// </summary>
    private static IEnumerable<(string Rule, int Index)> DeclarationBreaks(string css)
    {
        foreach (Match declaration in DeclarationRegex().Matches(css))
        {
            var value = declaration.Groups["value"];
            if (declaration.Groups["property"].Value.Equals("text-align", StringComparison.OrdinalIgnoreCase) && value.Value.TrimStart().StartsWith("justify", StringComparison.OrdinalIgnoreCase))
                yield return ("W7", value.Index);

            foreach (Match color in HardCodedColorRegex().Matches(value.Value))
                yield return ("C8", value.Index + color.Index);
        }
    }

    /// <summary>
    /// Blanks out the comments of a source, keeping its line breaks, so that the words of a comment break no rule.
    /// </summary>
    /// <returns>The source without its comments, and every comment with the line it starts on.</returns>
    private static (string Code, List<(int Line, string Text)> Comments) WithoutComments(string source, string path)
    {
        var commentRegex = path.EndsWith(".razor", StringComparison.Ordinal)
            ? RazorCommentRegex()
            : path.EndsWith(".css", StringComparison.Ordinal) ? CssCommentRegex() : CSharpCommentRegex();

        var code = new StringBuilder(source);
        var comments = new List<(int Line, string Text)>();
        foreach (Match comment in commentRegex.Matches(source))
        {
            comments.Add((LineOf(source, comment.Index), comment.Value));
            for (var position = comment.Index; position < comment.Index + comment.Length; position++)
                if (code[position] is not ('\n' or '\r'))
                    code[position] = ' ';
        }

        return (code.ToString(), comments);
    }

    /// <summary>
    /// Whether an exception for the rule covers the break: the last comment which starts on or before its line
    /// marks it.
    /// </summary>
    private static bool IsCovered((string Rule, int Line) hit, List<(int Line, string Text)> comments)
    {
        var lastComment = comments.LastOrDefault(comment => comment.Line <= hit.Line);
        return lastComment.Text is not null && MarkerRegex().Matches(lastComment.Text).Any(marker => marker.Groups["rule"].Value == hit.Rule);
    }

    /// <summary>
    /// Finds the files of the chat view: the chat page and every component of the app which it renders, directly
    /// or through others, with their code and their styles.
    /// </summary>
    private static List<string> ChatViewFiles(string appDirectory)
    {
        var components = SourceFiles(appDirectory, ".razor").ToLookup(path => Path.GetFileNameWithoutExtension(path));
        var inView = new HashSet<string>();
        var waiting = new Queue<string>([CHAT_PAGE]);
        while (waiting.TryDequeue(out var name))
        {
            if (CONTENT_VIEWS.Contains(name) || !components.Contains(name) || !inView.Add(name))
                continue;

            foreach (var path in components[name])
                foreach (Match tag in ComponentTagRegex().Matches(WithoutComments(File.ReadAllText(path), path).Code))
                    waiting.Enqueue(tag.Groups["name"].Value);
        }

        return inView.SelectMany(name => components[name]).SelectMany(FilesOfComponent).ToList();
    }

    private static IEnumerable<string> FilesOfComponent(string razorPath)
    {
        yield return razorPath;
        foreach (var path in Directory.EnumerateFiles(Path.GetDirectoryName(razorPath)!, $"{Path.GetFileName(razorPath)}.*"))
            if (path.EndsWith(".cs", StringComparison.Ordinal) || path.EndsWith(".css", StringComparison.Ordinal))
                yield return path;
    }

    /// <summary>
    /// Reads the exceptions which Design.md lists, each with its rule and the name of its file.
    /// </summary>
    private static List<(string Rule, string? File)> ListedExceptions(string design)
    {
        var start = design.IndexOf("\n## Exceptions", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), "Design.md has no section \"Exceptions\".");

        var end = design.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        var listed = new List<(string Rule, string? File)>();
        foreach (var line in design[start..(end < 0 ? design.Length : end)].Split('\n'))
        {
            var cells = line.Split('|');
            if (cells.Length < 4 || !RuleIdRegex().IsMatch(cells[1].Trim()))
                continue;

            var file = CodeSpanRegex().Matches(cells[2]).Select(match => match.Groups["code"].Value).FirstOrDefault(code => SourceFileNameRegex().IsMatch(code));
            listed.Add((cells[1].Trim(), file is null ? null : Path.GetFileName(file)));
        }

        return listed;
    }

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    private static string Relative(string appDirectory, string path) => Path.GetRelativePath(appDirectory, path).Replace('\\', '/');

    private static IEnumerable<string> SourceFiles(string appDirectory, params string[] extensions) => Directory.EnumerateFiles(appDirectory, "*", SearchOption.AllDirectories)
        .Where(path => Path.GetRelativePath(appDirectory, path).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"))
        .Where(path => extensions.Any(extension => path.EndsWith(extension, StringComparison.Ordinal)));

    [GeneratedRegex(@"\bTypo\.(?:h1|h2|h3|h4|h5|subtitle1|subtitle2|overline)\b")]
    private static partial Regex TypoRegex();

    [GeneratedRegex(@"<MudAlert\b")]
    private static partial Regex AlertRegex();

    [GeneratedRegex(@"<MudJustified(?:Text|Markdown)\b")]
    private static partial Regex JustifiedRegex();

    [GeneratedRegex(@"\stitle=""")]
    private static partial Regex TitleAttributeRegex();

    [GeneratedRegex(@"<MudProgress(?<kind>Circular|Linear)\b")]
    private static partial Regex ProgressRegex();

    [GeneratedRegex(@"\sIndeterminate=""(?!@?false"")")]
    private static partial Regex IndeterminateRegex();

    [GeneratedRegex(@"<(?:MudButton|MudIconButton|MudToggleIconButton|MudFab|MudCopyClipboardButton)\b")]
    private static partial Regex ButtonRegex();

    [GeneratedRegex(@"\sColor=""@?Color\.(?:Warning|Info|Success|Secondary|Tertiary)""")]
    private static partial Regex ButtonColorRegex();

    [GeneratedRegex(@"\s[Ss]tyle=""(?<style>[^""]*)""")]
    private static partial Regex StyleAttributeRegex();

    [GeneratedRegex(@"(?<property>[-\w]+)\s*:\s*(?<value>[^;{}]+)")]
    private static partial Regex DeclarationRegex();

    [GeneratedRegex(@"#[0-9a-f]{3,8}(?![\w-])|\b(?:rgba?|hsla?)\((?!\s*var\()|(?<![\w-])(?:white|black|gr[ae]y|silver|red|orange|yellow|green|blue|purple|pink|brown|(?:light|dark)gr[ae]y|gainsboro|whitesmoke)(?![\w-])", RegexOptions.IgnoreCase)]
    private static partial Regex HardCodedColorRegex();

    [GeneratedRegex(@"@\*.*?\*@|<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex RazorCommentRegex();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex CssCommentRegex();

    [GeneratedRegex(@"/\*.*?\*/|//[^\n]*", RegexOptions.Singleline)]
    private static partial Regex CSharpCommentRegex();

    [GeneratedRegex(@"Design exception (?<rule>[A-Z][0-9]+):(?<reason>[ \t]*[\p{L}\p{N}])?")]
    private static partial Regex MarkerRegex();

    [GeneratedRegex(@"<(?<name>[A-Z][A-Za-z0-9]*)\b")]
    private static partial Regex ComponentTagRegex();

    [GeneratedRegex(@"^[A-Z][0-9]+$")]
    private static partial Regex RuleIdRegex();

    [GeneratedRegex(@"`(?<code>[^`]+)`")]
    private static partial Regex CodeSpanRegex();

    [GeneratedRegex(@"\.(?:razor|cs|css|js)$")]
    private static partial Regex SourceFileNameRegex();

    private static string AppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "MindWork AI Studio"));

    private static string DesignDocument([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "documentation", "Design.md"));
}