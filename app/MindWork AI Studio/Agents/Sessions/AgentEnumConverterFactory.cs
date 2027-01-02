using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

using AIStudio.Agents.Harnesses;
using AIStudio.Chat;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// Knows for every enumeration of an agent session what a value counts as which this version of AI Studio does not know.
/// </summary>
/// <remarks>
/// Organizations update late, so a session may come from a newer version, as a chat may. An older version only shows
/// such a session, see AgentSession.IsReadOnly, so the value from here never replaces the unknown name in the file.
/// Still, nothing may look finished, allowed, or public here which is not.<br/><br/>
///
/// What a session shares with a chat, above all what protects the data of the user, stands in ChatEnumConverterFactory,
/// which AgentModeJson uses as well. AgentEnumConverterFactoryTests fails until every enumeration of a session has an
/// entry in one of them.
/// </remarks>
internal sealed class AgentEnumConverterFactory : JsonConverterFactory
{
    private static readonly FrozenDictionary<Type, Func<JsonSerializerOptions, JsonConverter>> CONVERTERS = new[]
    {
        // Nothing goes on by itself, and nothing counts as done:
        For(AgentSessionStatus.INTERRUPTED),
        For(AgentPlanStepStatus.OPEN),

        // Neither a report nor a result of the team:
        For(AgentMaterialKind.TOOL_RESULT),

        // The numbers of a budget count, not its level:
        For(AgentBudgetLevel.SMALL),

        // No flow with them is sound, and nothing was approved:
        For(AgentFlowStationKind.UNKNOWN),
        For(AgentFlowHandoverKind.UNKNOWN),
        For(AgentFlowOutcome.NEEDS_CHANGES),
    }.ToFrozenDictionary();

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) => CONVERTERS.ContainsKey(typeToConvert);

    /// <inheritdoc />
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) => CONVERTERS[typeToConvert](options);

    private static KeyValuePair<Type, Func<JsonSerializerOptions, JsonConverter>> For<TEnum>(TEnum whenUnknown) where TEnum : struct, Enum => new(typeof(TEnum), options => new ChatEnumConverter<TEnum>(whenUnknown, options));
}