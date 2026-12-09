namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// The assistants which ask once, before they work in the background, whether their tools may run, see ToolRunConsentService.
/// </summary>
/// <remarks>
/// Such an assistant cannot show a single tool call for confirmation, so it depends on the option to allow a tool
/// beforehand, DataTools.AllowApprovingToolsForWholeChat. When the user switches that option off, the tool settings
/// name every assistant listed here, with what happens to it. The assistant takes its options from its entry, so what
/// the warning says and what the assistant does cannot drift apart. Whoever asks through ToolRunConsentService
/// therefore adds the assistant here.
/// </remarks>
public static class ToolRunConsentAssistants
{
    /// <summary>
    /// The BeyondFacts Lab, whose research exists for its web search and does not start without it, see BflWebResearchConsent.
    /// </summary>
    public static readonly ToolRunConsentAssistant BEYOND_FACTS_LAB = new(Components.BEYOND_FACTS_LAB_ASSISTANT, MayRunWithoutTools: false);

    /// <summary>
    /// The batch processing, which works on each document in a hidden chat.
    /// </summary>
    public static readonly ToolRunConsentAssistant BATCH_PROCESSING = new(Components.BATCH_PROCESSING_ASSISTANT, MayRunWithoutTools: true);

    /// <summary>
    /// The SWOT analysis, which researches in hidden chats.
    /// </summary>
    public static readonly ToolRunConsentAssistant SWOT_ANALYSIS = new(Components.SWOT_ANALYSIS_ASSISTANT, MayRunWithoutTools: true);

    /// <summary>
    /// The Slide Assistant, whose answers stay hidden, see AssistantBase.ApproveToolsForHiddenAnswerAsync.
    /// </summary>
    public static readonly ToolRunConsentAssistant SLIDE_BUILDER = new(Components.SLIDE_BUILDER_ASSISTANT, MayRunWithoutTools: true);

    /// <summary>
    /// Every such assistant, in the order the warning names them.
    /// </summary>
    public static readonly IReadOnlyList<ToolRunConsentAssistant> ALL = [BEYOND_FACTS_LAB, BATCH_PROCESSING, SWOT_ANALYSIS, SLIDE_BUILDER];

    /// <summary>
    /// Finds the entry of an assistant.
    /// </summary>
    /// <param name="component">The assistant.</param>
    /// <returns>Its entry, or null for an assistant which never asks before it works in the background.</returns>
    public static ToolRunConsentAssistant? Find(Components component) => ALL.FirstOrDefault(assistant => assistant.Component == component);
}