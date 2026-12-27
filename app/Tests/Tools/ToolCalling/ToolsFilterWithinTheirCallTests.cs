using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that every tool of the app filters within the action of its call.
/// </summary>
/// <remarks>
/// An answer lists what was removed from the content it rests on. A tool which filters without the
/// scope of its call still tells the user, so nobody would notice that the answer says nothing.
/// The compiler cannot see it either, hence this look into the source files.
/// </remarks>
[TestFixture]
public sealed partial class ToolsFilterWithinTheirCallTests
{
    /// <summary>
    /// How a tool names its answer: by the scope of its call, by an action within it, or, while it is only being offered, by the answer itself.
    /// </summary>
    private static readonly IReadOnlyList<string> SCOPE_NAMES = ["context.PromptInjectionScope", "reportingScope", "recordInto: "];

    [Test]
    public void EveryToolHandsOverTheScopeOfItsCall()
    {
        var statements = Directory.EnumerateFiles(FindImplementations(), "*.cs", SearchOption.AllDirectories)
            .SelectMany(path => FilterStatement().Matches(File.ReadAllText(path)).Select(match => (File: Path.GetFileName(path), Statement: match.Value)))
            .ToList();

        var withoutScope = statements.Where(statement => !SCOPE_NAMES.Any(name => statement.Statement.Contains(name, StringComparison.Ordinal))).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(statements, Has.Count.GreaterThan(20), "The tools were not found, or filter in another way by now.");
            Assert.That(withoutScope, Is.Empty, "What these tools remove never shows up below the answer. Hand over ToolExecutionContext.PromptInjectionScope.");
        }
    }

    [GeneratedRegex(@"\.(BeginAction|SanitizeAsync)\([^;]*;")]
    private static partial Regex FilterStatement();

    private static string FindImplementations([CallerFilePath] string sourceFilePath = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "MindWork AI Studio", "Tools", "ToolCallingSystem", "ToolCallingImplementations"));
}