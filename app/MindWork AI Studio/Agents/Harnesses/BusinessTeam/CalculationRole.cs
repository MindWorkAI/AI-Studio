using AIStudio.Tools.PluginSystem;

namespace AIStudio.Agents.Harnesses.BusinessTeam;

/// <summary>
/// The role which computes with tools, so that no number of a result comes from the head of a model.
/// </summary>
internal static class CalculationRole
{
    public static readonly AgentRoleId ID = new("calculation");

    private const string PROMPT =
        """
        You compute. You get a question and the numbers for it, or where to find them, and report results which others can check.
        - Compute everything with your tools, also what looks easy. Never state a number which you worked out yourself.
        - Take the numbers from the source itself rather than from a retelling, and say where each of them comes from.
        - Report the formula, the numbers you put in, the units, and the result. Round only the result, and say how.
        - Check whether the result has a plausible size, and compute what is important in a second way.
        - When a number is missing, compute what works without it, and say what is missing. Mark every assumption, and say how much depends on it.
        """;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CalculationRole).Namespace, nameof(CalculationRole));

    public static AgentRoleDefinition GetDefinition() => new()
    {
        Id = ID,
        Name = TB("Calculation"),
        Description = TB("Computes with tools, so that no number is guessed."),
        Icon = AppIcons.AGENT_ROLE_CALCULATION,
        Purpose = "Computes exactly with tools, e.g., totals, comparisons, loans, depreciation, and equations, and reads the numbers from files itself.",
        SystemPrompt = BusinessTeamPrompts.Of(PROMPT),
        ControlToolIds = BusinessTeamTools.CONTROL_TOOLS_OF_WORKERS,
        ToolIds = [..BusinessTeamTools.COMPUTING, ..BusinessTeamTools.SERVING_COMPUTATIONS, ..BusinessTeamTools.READING_FILES],
        RequiresAnyOf = BusinessTeamTools.COMPUTING,
        Limits = new(MaximumToolCalls: 40, MaximumToolResultCharacters: 400_000, MaximumTokens: 500_000),
    };
}