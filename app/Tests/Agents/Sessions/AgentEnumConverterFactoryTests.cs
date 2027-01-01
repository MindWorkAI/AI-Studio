using System.Text.Json;

using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Tests.Serialization;

namespace AIStudio.Tests.Agents.Sessions;

/// <summary>
/// Checks that no value of an enumeration keeps a session of the agent team from loading, and that an unknown one never
/// makes something look finished, allowed, or public.
/// </summary>
[TestFixture]
public sealed class AgentEnumConverterFactoryTests
{
    private const string UNKNOWN_NAME = "\"FROM_A_NEWER_VERSION\"";

    private static IEnumerable<Type> EnumerationsOfASession() => JsonTestRoots.Stored()
        .Select(testCase => (JsonTestRoot)testCase.Arguments[0]!)
        .Where(root => ReferenceEquals(root.Options, AgentModeJson.OPTIONS) || ReferenceEquals(root.Options, AgentModeJson.LINE_OPTIONS))
        .SelectMany(root => JsonTypeGraph.Collect(root.Type, root.Options))
        .Select(type => Nullable.GetUnderlyingType(type) ?? type)
        .Where(type => type.IsEnum)
        .Distinct()
        .OrderBy(type => type.FullName, StringComparer.Ordinal);

    [TestCaseSource(nameof(EnumerationsOfASession))]
    public void EveryEnumerationOfASessionHasAValueForUnknownOnes(Type enumeration)
    {
        Assert.That(new AgentEnumConverterFactory().CanConvert(enumeration) || new ChatEnumConverterFactory().CanConvert(enumeration), Is.True, $"{enumeration.FullName} is part of an agent session. Add it to AgentEnumConverterFactory; when it protects data of the user, with its strictest value.");

        var whenUnknown = JsonSerializer.Deserialize(UNKNOWN_NAME, enumeration, AgentModeJson.OPTIONS)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Enum.IsDefined(enumeration, whenUnknown), Is.True);
            foreach (var value in Enum.GetValues(enumeration))
                Assert.That(JsonSerializer.Deserialize(JsonSerializer.Serialize(value, enumeration, AgentModeJson.OPTIONS), enumeration, AgentModeJson.OPTIONS), Is.EqualTo(value));
        }
    }

    [Test]
    public void AnUnknownValueNeverLooksFinished()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(JsonSerializer.Deserialize<AgentSessionStatus>(UNKNOWN_NAME, AgentModeJson.OPTIONS), Is.EqualTo(AgentSessionStatus.INTERRUPTED));
            Assert.That(JsonSerializer.Deserialize<AgentPlanStepStatus>(UNKNOWN_NAME, AgentModeJson.OPTIONS), Is.EqualTo(AgentPlanStepStatus.OPEN));
            Assert.That(JsonSerializer.Deserialize<AgentBudgetLevel>(UNKNOWN_NAME, AgentModeJson.OPTIONS), Is.EqualTo(AgentBudgetLevel.SMALL));
        }
    }
}