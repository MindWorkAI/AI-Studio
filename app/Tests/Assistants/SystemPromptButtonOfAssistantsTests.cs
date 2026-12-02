using System.Reflection;
using System.Runtime.CompilerServices;

using AIStudio.Assistants;
using AIStudio.Assistants.BiasDay;
using AIStudio.Assistants.Dynamic;
using AIStudio.Assistants.ModelComparison;
using AIStudio.Assistants.SWOTAnalysis;
using AIStudio.Tools.AssistantLaunch;

namespace AIStudio.Tests.Assistants;

/// <summary>
/// Holds which assistants let the user look at the system prompt of their next request.
/// </summary>
/// <remarks>
/// Every assistant shows it, unless its run sends several requests with system prompts of their own,
/// since one of them alone would hide what the others send, or unless its prompt holds something which
/// the run decides only when it starts, such as the drawn bias. A new assistant which hides it has to
/// be added to this list, so that the decision shows up as a change of this table. The assistants are
/// created without running their constructors, because only their decision is read.
/// </remarks>
[TestFixture]
public sealed class SystemPromptButtonOfAssistantsTests
{
    private static readonly Assembly APP = typeof(AssistantLaunchService).Assembly;

    private static readonly HashSet<Type> WITHOUT_SYSTEM_PROMPT =
    [
        typeof(AssistantModelComparison),
        typeof(AssistantSWOTAnalysis),
        typeof(BiasOfTheDayAssistant),
    ];

    private static IEnumerable<Type> Assistants() => APP.GetTypes()
        .Where(type => type is { IsAbstract: false, IsClass: true } && IsAssistant(type))
        .OrderBy(type => type.FullName, StringComparer.Ordinal);

    [TestCaseSource(nameof(Assistants))]
    public void TheAssistantKeepsItsDecision(Type assistant) => Assert.That(ShowsSystemPrompt(assistant), Is.EqualTo(!WITHOUT_SYSTEM_PROMPT.Contains(assistant)));

    [Test]
    public void AssistantPluginsShowTheirSystemPrompt() => Assert.That(ShowsSystemPrompt(typeof(AssistantDynamic)), Is.True);

    [Test]
    public void EveryListedTypeIsAnAssistant() => Assert.That(WITHOUT_SYSTEM_PROMPT, Is.SubsetOf(Assistants()));

    private static bool ShowsSystemPrompt(Type assistant)
    {
        var instance = RuntimeHelpers.GetUninitializedObject(assistant);
        var property = assistant.GetProperty("ShowsSystemPrompt", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (bool)property.GetValue(instance)!;
    }

    private static bool IsAssistant(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(AssistantBase<>))
                return true;

        return false;
    }
}