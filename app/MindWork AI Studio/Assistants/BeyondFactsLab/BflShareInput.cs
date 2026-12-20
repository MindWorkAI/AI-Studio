using System.Globalization;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// What a session shared with the research team of the BeyondFacts Lab is put together from.
/// </summary>
/// <param name="Forms">The forms of the preparation, by their steps.</param>
/// <param name="WorkStates">The work states of the preparation, by their steps; a step which is missing has none.</param>
/// <param name="Results">The results of the preparation, by their kinds; a kind which is missing has none.</param>
/// <param name="Conversations">The conversations of the steps as the person saw them, by their steps.</param>
/// <param name="Materials">The material of the preparation; only how much of each kind there is goes into the session.</param>
/// <param name="ResearchTopics">The topics on which the lab researched the event on the web.</param>
/// <param name="ResearchedPeople">How many people of the list of participants the lab researched in depth; their names and the research itself stay out.</param>
/// <param name="IncludePersonalDisclosures">Whether personal disclosures go into the session, e.g., how the topic touches the person.</param>
/// <param name="AppVersion">The version of AI Studio, since the prompts of the lab change with it.</param>
/// <param name="SharedAtUtc">When the person shares the session.</param>
/// <param name="Culture">The culture for dates and numbers, the one of the language of the app.</param>
/// <param name="ValueDeck">The value deck in the language of the app, with which the session shows the card sort of the person; null leaves the card sort out.</param>
/// <param name="Stories">The stories of the window "Another reality", or null when this version cannot read them; without personal disclosures, only how many of each kind there are goes into the session.</param>
/// <param name="Simulation">Whom the conversation of the step "Test situation" plays right now; only its mode and how many people it plays go into the session, never their names. Null counts as generic counterparts.</param>
public sealed record BflShareInput(IReadOnlyDictionary<BflStep, BflStepFormData> Forms, IReadOnlyDictionary<BflStep, BflWorkState> WorkStates, IReadOnlyDictionary<BflResultKind, BflResult> Results, IReadOnlyDictionary<BflStep, IReadOnlyList<BflConversationMessage>> Conversations, IReadOnlyList<BflMaterial> Materials, IReadOnlyCollection<BflResearchTopic> ResearchTopics, int ResearchedPeople, bool IncludePersonalDisclosures, string AppVersion, DateTimeOffset SharedAtUtc, CultureInfo Culture, BflValueDeck? ValueDeck, BflStoryCollection? Stories, BflEffectiveSimulation? Simulation = null);