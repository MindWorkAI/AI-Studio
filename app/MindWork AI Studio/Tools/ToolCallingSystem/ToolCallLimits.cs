using AIStudio.Models;
using AIStudio.Settings;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// How much the tools may contribute to one answer, decided once per request.
/// </summary>
/// <remarks>
/// The limits travel with the request in ToolCallingLoopContext.Limits, so all of its rounds keep to the same
/// numbers, also when somebody changes the settings meanwhile. Whichever limit is reached first ends the tool
/// calls of the answer, see ToolSelectionRules.GetToolCallsUnavailableInstruction.
/// </remarks>
/// <param name="MaxToolCalls">How many tool calls the model may make. Declined and invalid calls count as well.</param>
/// <param name="MaxResultCharacters">How many characters the results of all calls may have together, see ToolCallOutcome.ResultBudgetCharacters.</param>
public sealed record ToolCallLimits(int MaxToolCalls, long MaxResultCharacters)
{
    /// <summary>
    /// The limits of a request which says nothing about its settings or its model.
    /// </summary>
    public static readonly ToolCallLimits DEFAULT = new(ToolSelectionRules.DEFAULT_MAX_TOOL_CALLS, ToolSelectionRules.DEFAULT_MAX_TOOL_RESULT_CHARACTERS);

    /// <summary>
    /// How many characters a token of a tool result has, when the limit is derived from a context window.
    /// </summary>
    /// <remarks>
    /// On the low side on purpose: English has about four characters per token, many other languages fewer.
    /// </remarks>
    private const int CHARACTERS_PER_TOKEN = 3;

    /// <summary>
    /// Decides the limits of a request.
    /// </summary>
    /// <param name="settingsManager">The settings.</param>
    /// <param name="provider">The settings of the provider and model of the request, see IProvider.CreateSettingsProvider.</param>
    /// <returns>The limits of the request.</returns>
    public static ToolCallLimits From(SettingsManager settingsManager, Settings.Provider provider) => new(MaxToolCallsOf(settingsManager), MaxResultCharactersFor(provider.GetModelProfile().Context));

    /// <summary>
    /// Reads how many tool calls the model may make for one answer, see DataTools.MaxToolCalls.
    /// </summary>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The number from the settings, or the nearest one within the supported range.</returns>
    public static int MaxToolCallsOf(SettingsManager settingsManager) => Math.Clamp(settingsManager.ConfigurationData.Tools.MaxToolCalls, ToolSelectionRules.LOWEST_MAX_TOOL_CALLS, ToolSelectionRules.HIGHEST_MAX_TOOL_CALLS);

    /// <summary>
    /// Decides how many characters the results of all tool calls may have together, for a model with this context window.
    /// </summary>
    /// <remarks>
    /// The results may fill about half of the window, so that the conversation, its documents, and the answer keep the
    /// other half. The default is the least, also for a small or an unknown window. There is a highest value as well,
    /// because every further round sends all results again, which gets slow and expensive. Only the window counts here,
    /// not how full the chat is already; ContextWindowRoom measures that.
    /// </remarks>
    /// <param name="window">The context window of the model.</param>
    /// <returns>The limit in characters.</returns>
    internal static long MaxResultCharactersFor(ContextWindow window) => window.IsKnown
        ? Math.Clamp((long)window.DefaultTokens * CHARACTERS_PER_TOKEN / 2, ToolSelectionRules.DEFAULT_MAX_TOOL_RESULT_CHARACTERS, ToolSelectionRules.HIGHEST_MAX_TOOL_RESULT_CHARACTERS)
        : ToolSelectionRules.DEFAULT_MAX_TOOL_RESULT_CHARACTERS;
}