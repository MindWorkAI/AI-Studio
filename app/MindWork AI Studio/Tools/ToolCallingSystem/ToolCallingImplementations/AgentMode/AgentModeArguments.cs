using System.Text.Json;

using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Sessions;
using AIStudio.Chat;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// Reads the arguments which several control tools share, and refuses wrong ones, see ToolArgumentReader.
/// </summary>
internal static class AgentModeArguments
{
    /// <summary>
    /// The argument with the number of a step of the plan.
    /// </summary>
    public const string STEP_ID_ARGUMENT = "step_id";

    /// <summary>
    /// The argument with the ID of a role.
    /// </summary>
    public const string ROLE_ARGUMENT = "role";

    /// <summary>
    /// The argument with the IDs of materials.
    /// </summary>
    public const string MATERIAL_IDS_ARGUMENT = "material_ids";

    private const string MATERIAL_IDS_EXPECTATION = """a list of IDs such as ["m1", "m2"], or an empty list""";

    /// <summary>
    /// How much of a wrong ID a refusal repeats back to the model.
    /// </summary>
    private const int MAX_SHOWN_ID_LENGTH = 40;

    /// <summary>
    /// The refusal of a property of an entry of a list, which also says which entry it is.
    /// </summary>
    /// <param name="entryName">What the model knows the entry as, such as "Step 2".</param>
    /// <param name="refusal">The refusal of the property.</param>
    public static ArgumentException Within(string entryName, ArgumentException refusal) => new($"{entryName}: {refusal.Message}", refusal);

    /// <summary>
    /// Reads the ID of a role.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roles">The roles the model may name.</param>
    /// <exception cref="ArgumentException">The argument is missing, or names none of them.</exception>
    public static AgentRoleId ReadRole(JsonElement arguments, IReadOnlyList<AgentRoleReadiness> roles) => new(ToolArgumentReader.ReadRequiredChoice(arguments, ROLE_ARGUMENT, IdsOf(roles)));

    /// <summary>
    /// Reads the number of a step, and finds the step in the plan.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="plan">The plan, or null when there is none.</param>
    /// <exception cref="ArgumentException">The argument is missing, or the plan has no such step.</exception>
    public static AgentPlanStep ReadStep(JsonElement arguments, AgentPlan? plan)
    {
        var stepId = ToolArgumentReader.ReadRequiredPositiveInt(arguments, STEP_ID_ARGUMENT);
        return plan?.Steps.Find(step => step.Id == stepId) ?? throw new ArgumentException($"Argument '{STEP_ID_ARGUMENT}' must be the number of a step of the plan, but there is no step {stepId}.");
    }

    /// <summary>
    /// Reads the IDs of materials, which may be none.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="materialStore">The materials of the sessions.</param>
    /// <param name="sessionKey">The session.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The IDs of materials which exist, each of them once.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no list, or names something else.</exception>
    public static async Task<IReadOnlyList<string>> ReadMaterialIdsAsync(JsonElement arguments, AgentMaterialStore materialStore, AgentSessionKey sessionKey, CancellationToken token)
    {
        List<string> ids = [];
        foreach (var value in ToolArgumentReader.ReadRequiredValues(arguments, MATERIAL_IDS_ARGUMENT, MATERIAL_IDS_EXPECTATION))
        {
            if (!ToolArgumentReader.TryGetText(value, out var id))
                throw new ArgumentException($"Every value of argument '{MATERIAL_IDS_ARGUMENT}' must be the ID of a material such as m1, but one was {ToolArgumentReader.Echo(value)}.");

            if (await materialStore.TryFindAsync(sessionKey, id, token) is not { } material)
                throw new ArgumentException($"Argument '{MATERIAL_IDS_ARGUMENT}' names the material '{id.Shorten(MAX_SHOWN_ID_LENGTH)}', but this task has none with this ID.");

            if (!ids.Contains(material.Id, StringComparer.Ordinal))
                ids.Add(material.Id);
        }

        return ids;
    }

    /// <summary>
    /// The IDs of roles as texts, for a schema.
    /// </summary>
    /// <param name="roles">The roles.</param>
    public static string[] IdsOf(IReadOnlyList<AgentRoleReadiness> roles) => [..roles.Select(role => role.Role.Id.Value)];

    /// <summary>
    /// Lists roles with what they are there for, as an indented list for the instructions of a tool.
    /// </summary>
    /// <param name="roles">The roles.</param>
    /// <returns>One line for each role, each of them starting with a line break.</returns>
    public static string Describe(IReadOnlyList<AgentRoleReadiness> roles) => string.Concat(roles.Select(role => $"\n  - `{role.Role.Id}`: {role.Role.Purpose}"));
}