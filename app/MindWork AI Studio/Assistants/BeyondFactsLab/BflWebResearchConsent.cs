using System.Collections.Concurrent;
using System.Collections.Frozen;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Asks once per preparation whether the research agents of the BeyondFacts Lab may search the web, see ToolRunConsentService.
/// </summary>
/// <remarks>
/// <para>
/// The agents work in hidden chats, see BflResearchRunner and BflStoryTeller, and search the web and read pages many
/// times, so a confirmation of each call would not scale, and nobody could give it there anyway. The person therefore
/// decides once, when they start a research or a story; the pages of the lab already say that it researches on the web,
/// and what it sends there. Without the web, a research makes no sense, so it does not start when the person declines.
/// </para>
/// <para>
/// The consent holds for the preparation until AI Studio closes, like an allowance for a chat, and is never stored:
/// otherwise, every click on a topic would ask again. A singleton, which the runner and the teller read whenever they
/// prepare a hidden chat, see ApprovedCollectionIdsOf.
/// </para>
/// </remarks>
/// <param name="consentService">Asks the person, where the settings call for it.</param>
public sealed class BflWebResearchConsent(ToolRunConsentService consentService)
{
    private static readonly IReadOnlySet<string> NONE = FrozenSet<string>.Empty;

    private static string TA(string fallbackEN) => Tools.PluginSystem.I18N.I.TA(fallbackEN, typeof(BflWebResearchConsent).Namespace, nameof(BflWebResearchConsent));

    /// <summary>
    /// The tool collections the person allowed, by the IDs of the preparations.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, IReadOnlySet<string>> approvedByProject = new();

    /// <summary>
    /// Asks the person, where needed, whether the research of a preparation may search the web.
    /// </summary>
    /// <remarks>
    /// It asks nothing when the settings let the tools run without asking, or when the person allowed them for this
    /// preparation before. Call it from a page, before a research or a story starts.
    /// </remarks>
    /// <param name="dialogService">The dialog service of the page.</param>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <returns>True when the research may start.</returns>
    public async Task<bool> AskAsync(IDialogService dialogService, Guid projectId)
    {
        // Its entry says that a research does not start without the web, and the tool settings warn about it:
        var options = ToolRunConsentAssistants.BEYOND_FACTS_LAB.Options with
        {
            Explanation = TA("The lab researches on the web with several agents: one for each topic, and several for each person you choose. They receive only the public details about the event, the names and list entries of these people, and, for a story, the perspective you enter. Your other details, your material, your work states, and your conversations stay in your preparation and never reach a search. Your decision holds for this preparation until you close AI Studio."),
        };

        var consent = await consentService.AskAsync(dialogService, BflResearchRunner.TOOL_IDS, options, this.ApprovedCollectionIdsOf(projectId));
        if (consent.ApprovedCollectionIds.Count > 0)
            this.approvedByProject.AddOrUpdate(projectId, consent.ApprovedCollectionIds, (_, earlier) => earlier.Union(consent.ApprovedCollectionIds).ToFrozenSet(StringComparer.Ordinal));

        return consent.MayStart;
    }

    /// <summary>
    /// Gets the tool collections the person allowed for the research of a preparation, for every hidden chat of it.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <returns>The collections; none before the person allowed any.</returns>
    public IReadOnlySet<string> ApprovedCollectionIdsOf(Guid projectId) => this.approvedByProject.GetValueOrDefault(projectId, NONE);
}