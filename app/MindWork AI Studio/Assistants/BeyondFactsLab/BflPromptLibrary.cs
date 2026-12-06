using System.Collections.Frozen;

using AIStudio.Settings.DataModel;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Reads the prompts and the knowledge base of the BeyondFacts Lab, which come with AI Studio.
/// </summary>
/// <remarks>
/// The files are German Markdown below Assistants/BeyondFactsLab, embedded into the app. A development build reads
/// them from the disk, so that a changed prompt shows in the next request without building again; see AppResources.
/// While the person allows it, files in the folder for prompt overrides replace them, see BflPromptOverrides.
/// </remarks>
public static class BflPromptLibrary
{
    /// <summary>
    /// The folder of the lab, relative to the project folder.
    /// </summary>
    private const string FOLDER = "Assistants/BeyondFactsLab";

    /// <summary>
    /// The prompt every chat of the lab starts with: role, principles, and the places of the other parts.
    /// </summary>
    public const string CORE_PATH = FOLDER + "/Prompts/core.md";

    /// <summary>
    /// The guide by Lara Wüster (TUM), which every chat of the lab keeps in its context.
    /// </summary>
    public const string KNOWLEDGE_PATH = FOLDER + "/Knowledge/beyondfacts-paper.md";

    /// <summary>
    /// The prompt of the conversation in which the lab tells whether it fits a task. It stands on its own, without
    /// the core and the guide.
    /// </summary>
    public const string ONBOARDING_PATH = FOLDER + "/Prompts/onboarding.md";

    /// <summary>
    /// The request which lets the model write the work state of a step, at the end of the conversation of the step.
    /// </summary>
    public const string WORK_STATE_PATH = FOLDER + "/Prompts/work-state.md";

    /// <summary>
    /// The request which lets the model suggest values for the empty fields of a step from the material, see
    /// BflFieldSuggestionGenerator.
    /// </summary>
    public const string FIELD_SUGGESTIONS_PATH = FOLDER + "/Prompts/field-suggestions.md";

    /// <summary>
    /// The folder of the requests which let the model write a result, one for each kind a model writes.
    /// </summary>
    private const string RESULTS_FOLDER = FOLDER + "/Prompts/results/";

    /// <summary>
    /// The folder of the prompts of the research agents: the prompt they share, and the task of each topic.
    /// </summary>
    private const string RESEARCH_FOLDER = FOLDER + "/Prompts/research/";

    /// <summary>
    /// The prompt every research agent starts with: its role, its rules, and the public details about the event.
    /// </summary>
    public const string RESEARCH_PATH = RESEARCH_FOLDER + "research.md";

    /// <summary>
    /// The prompt every agent of the research on a person starts with: its role, its rules, the person, what earlier
    /// stages found, and the public details about the event.
    /// </summary>
    public const string PERSON_RESEARCH_PATH = RESEARCH_FOLDER + "person.md";

    /// <summary>
    /// The prompt with which the lab suggests whom of a long list of participants to research. It knows the details of
    /// the preparation, so its request has no tools.
    /// </summary>
    public const string PARTICIPANT_SELECTION_PATH = RESEARCH_FOLDER + "participant-selection.md";

    /// <summary>
    /// The instruction to address the person formally.
    /// </summary>
    private const string ADDRESS_FORMAL_PATH = FOLDER + "/Prompts/snippets/address-formal.md";

    /// <summary>
    /// The instruction to address the person informally.
    /// </summary>
    private const string ADDRESS_INFORMAL_PATH = FOLDER + "/Prompts/snippets/address-informal.md";

    /// <summary>
    /// How the chats of the steps treat the guidelines of the organization; the core carries it only while there are
    /// any, see BflOrganizationRules.
    /// </summary>
    public const string ORGANIZATION_RULES_PATH = FOLDER + "/Prompts/snippets/organization-rules.md";

    /// <summary>
    /// What the conversation about whether the lab fits a task knows about the guidelines of the organization; it
    /// carries it only while there are any.
    /// </summary>
    public const string ONBOARDING_ORGANIZATION_RULES_PATH = FOLDER + "/Prompts/snippets/organization-rules-onboarding.md";

    /// <summary>
    /// The folder of the files which describe how the chat of the step "Test situation" plays people from the research.
    /// </summary>
    private const string SIMULATION_FOLDER = FOLDER + "/Prompts/simulation/";

    /// <summary>
    /// The rules for every simulation of people from the research: their limits, how the chat marks them, and how an
    /// exercise runs and ends.
    /// </summary>
    public const string PERSONA_PATH = SIMULATION_FOLDER + "persona.md";

    /// <summary>
    /// The folder of the prompts of the window "Another reality", which tells stories from other perspectives.
    /// </summary>
    private const string STORIES_FOLDER = FOLDER + "/Prompts/stories/";

    /// <summary>
    /// The prompt with which the lab suggests a perspective for a story. Its request has no tools.
    /// </summary>
    public const string PERSPECTIVE_PATH = STORIES_FOLDER + "perspective.md";

    /// <summary>
    /// The prompt with which the lab writes a fictional scene from a perspective. Its request has no tools.
    /// </summary>
    public const string SCENE_PATH = STORIES_FOLDER + "scene.md";

    /// <summary>
    /// The prompt of the agent which searches the web for a published text from a perspective and summarizes it.
    /// </summary>
    public const string LITERATURE_PATH = STORIES_FOLDER + "literature.md";

    /// <summary>
    /// The placeholders BflPromptComposer fills in the core.
    /// </summary>
    private static readonly FrozenSet<string> CORE_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.RESPONSE_LANGUAGE,
        BflPromptTemplate.ADDRESS_FORM,
        BflPromptTemplate.KNOWLEDGE,
        BflPromptTemplate.STEP,
        BflPromptTemplate.MATERIALS,
        BflPromptTemplate.TOOLS,
        BflPromptTemplate.RESEARCH,
        BflPromptTemplate.DETAILS,
        BflPromptTemplate.MISSING_DETAILS,
        BflPromptTemplate.WORK_STATES,
        BflPromptTemplate.ORGANIZATION_RULES);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the prompt of the onboarding.
    /// </summary>
    private static readonly FrozenSet<string> ONBOARDING_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.RESPONSE_LANGUAGE,
        BflPromptTemplate.ADDRESS_FORM,
        BflPromptTemplate.TOOLS,
        BflPromptTemplate.ORGANIZATION_RULES);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the request for a work state.
    /// </summary>
    private static readonly FrozenSet<string> WORK_STATE_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.SECTIONS,
        BflPromptTemplate.FIELDS);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the request for suggestions from the material.
    /// </summary>
    private static readonly FrozenSet<string> FIELD_SUGGESTIONS_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.FIELD_LIST);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the request for a result.
    /// </summary>
    private static readonly FrozenSet<string> RESULT_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.MISSING_WORK_STATES);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the prompt of the research agents.
    /// </summary>
    /// <remarks>
    /// Nothing but the public details about the event: no placeholder brings the material, the work states, or any
    /// other detail of a preparation into a research.
    /// </remarks>
    private static readonly FrozenSet<string> RESEARCH_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.RESPONSE_LANGUAGE,
        BflPromptTemplate.TOPIC,
        BflPromptTemplate.TOOL_CALLS,
        BflPromptTemplate.PUBLIC_DETAILS);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the prompt of the agents of the research on a person.
    /// </summary>
    /// <remarks>
    /// Nothing but public content: the public details about the event, the entry of the person in the list of
    /// participants, and what earlier stages found on the web. No placeholder brings the material, the work states, or
    /// any other detail of a preparation into a research.
    /// </remarks>
    private static readonly FrozenSet<string> PERSON_RESEARCH_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.RESPONSE_LANGUAGE,
        BflPromptTemplate.TOPIC,
        BflPromptTemplate.TOOL_CALLS,
        BflPromptTemplate.PERSON,
        BflPromptTemplate.EARLIER_STAGES,
        BflPromptTemplate.PUBLIC_DETAILS);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the prompt which suggests whom to research: the details of the
    /// preparation and the list of participants.
    /// </summary>
    private static readonly FrozenSet<string> PARTICIPANT_SELECTION_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.SELECTION_SIZE,
        BflPromptTemplate.DETAILS,
        BflPromptTemplate.PARTICIPANTS);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the prompt which suggests a perspective for a story.
    /// </summary>
    /// <remarks>
    /// The topics and the short description of the appearance, and the perspectives so far: no personal detail, no
    /// material, no work state, and no conversation.
    /// </remarks>
    private static readonly FrozenSet<string> PERSPECTIVE_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.RESPONSE_LANGUAGE,
        BflPromptTemplate.STORY_CONTEXT,
        BflPromptTemplate.EARLIER_PERSPECTIVES);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the prompt of a fictional scene.
    /// </summary>
    /// <remarks>
    /// The perspective, and the topics and the short description of the appearance: no personal detail, no material,
    /// no work state, and no conversation.
    /// </remarks>
    private static readonly FrozenSet<string> SCENE_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.RESPONSE_LANGUAGE,
        BflPromptTemplate.PERSPECTIVE,
        BflPromptTemplate.STORY_CONTEXT);

    /// <summary>
    /// The placeholders BflPromptComposer fills in the prompt of the search for literature.
    /// </summary>
    /// <remarks>
    /// Nothing but the perspective and, while the event is public, its topic, since the agent searches the web.
    /// </remarks>
    private static readonly FrozenSet<string> LITERATURE_PLACEHOLDERS = FrozenSet.Create(StringComparer.Ordinal,
        BflPromptTemplate.RESPONSE_LANGUAGE,
        BflPromptTemplate.TOOL_CALLS,
        BflPromptTemplate.PERSPECTIVE,
        BflPromptTemplate.EVENT_TOPIC);

    /// <summary>
    /// The placeholders of every other file: none, because BflPromptComposer inserts these files as values.
    /// </summary>
    private static readonly FrozenSet<string> NO_PLACEHOLDERS = FrozenSet<string>.Empty;

    /// <summary>
    /// Gets the prompt of a step, named like the folder of the step.
    /// </summary>
    /// <param name="step">The step.</param>
    public static string StepPath(BflStep step) => $"{FOLDER}/Prompts/steps/{step.FolderName}.md";

    /// <summary>
    /// Gets the request which lets the model write a result.
    /// </summary>
    /// <param name="kind">The kind of result, one a model writes.</param>
    /// <exception cref="ArgumentOutOfRangeException">No model writes this kind of result.</exception>
    public static string ResultPath(BflResultKind kind) => kind switch
    {
        BflResultKind.POSITION_PAPER => RESULTS_FOLDER + "position-paper.md",
        BflResultKind.CONVERSATION_GUIDE => RESULTS_FOLDER + "conversation-guide.md",
        BflResultKind.QUESTIONS_AND_ANSWERS => RESULTS_FOLDER + "questions-and-answers.md",
        BflResultKind.OPEN_POINTS => RESULTS_FOLDER + "open-points.md",

        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No model writes this result.")
    };

    /// <summary>
    /// Gets the task of the research agent of a topic.
    /// </summary>
    /// <param name="topic">The topic of the research.</param>
    public static string ResearchTopicPath(BflResearchTopic topic) => $"{RESEARCH_FOLDER}{topic.FileStem}.md";

    /// <summary>
    /// Gets the task of the agent of a stage of the research on a person.
    /// </summary>
    /// <param name="stage">The stage of the research.</param>
    public static string PersonResearchStagePath(BflPersonResearchStage stage) => $"{RESEARCH_FOLDER}person-{stage.FileStem}.md";

    /// <summary>
    /// Gets the file which describes the simulation of a mode with people from the research.
    /// </summary>
    /// <param name="mode">The mode, one with people.</param>
    /// <exception cref="ArgumentOutOfRangeException">The mode plays generic counterparts, which need no file of their own.</exception>
    public static string SimulationPath(BflSimulationMode mode) => $"{SIMULATION_FOLDER}{mode.FileStem}.md";

    /// <summary>
    /// Gets the instruction for a form of address.
    /// </summary>
    /// <param name="addressForm">The form of address.</param>
    public static string AddressPath(AddressForm addressForm) => addressForm is AddressForm.INFORMAL ? ADDRESS_INFORMAL_PATH : ADDRESS_FORMAL_PATH;

    /// <summary>
    /// Gets every file of the lab's prompts, e.g., to check that the app comes with all of them.
    /// </summary>
    public static IReadOnlyList<string> AllPaths =>
    [
        CORE_PATH,
        KNOWLEDGE_PATH,
        ONBOARDING_PATH,
        WORK_STATE_PATH,
        FIELD_SUGGESTIONS_PATH,
        ..BflResultKind.All.Where(kind => kind.IsWrittenByModel).Select(ResultPath),
        RESEARCH_PATH,
        ..BflResearchTopic.All.Select(ResearchTopicPath),
        PERSON_RESEARCH_PATH,
        ..BflPersonResearchStage.All.Select(PersonResearchStagePath),
        PARTICIPANT_SELECTION_PATH,
        ..Enum.GetValues<AddressForm>().Select(AddressPath).Distinct(),
        ORGANIZATION_RULES_PATH,
        ONBOARDING_ORGANIZATION_RULES_PATH,
        ..BflStep.All.Select(StepPath),
        PERSONA_PATH,
        ..BflSimulationMode.All.Where(mode => mode.HasPeople).Select(SimulationPath),
        PERSPECTIVE_PATH,
        SCENE_PATH,
        LITERATURE_PATH
    ];

    /// <summary>
    /// Gets a file of the lab's prompts relative to the folder of the lab, e.g., "Prompts/core.md".
    /// </summary>
    /// <param name="path">The file, one of the paths of this class.</param>
    /// <exception cref="ArgumentException">The file lies outside the folder of the lab.</exception>
    public static string RelativePath(string path) => path.StartsWith(FOLDER + "/", StringComparison.Ordinal) ? path[(FOLDER.Length + 1)..] : throw new ArgumentException("The file lies outside the folder of the BeyondFacts Lab.", nameof(path));

    /// <summary>
    /// Gets the placeholders a file of the lab's prompts may contain.
    /// </summary>
    /// <remarks>
    /// BflPromptComposer fills placeholders in the core, in the prompt of the onboarding, in the requests for a work
    /// state, for suggestions from the material, and for a result, in the prompts of the research agents on topics and on people, in the prompt which
    /// suggests whom to research, and in the prompts of the stories only. It inserts every other file as a value,
    /// whose placeholders it leaves as they are, so that they would reach the model as text.
    /// </remarks>
    /// <param name="path">The file, one of the paths of this class.</param>
    public static IReadOnlySet<string> PlaceholdersOf(string path) => path switch
    {
        CORE_PATH => CORE_PLACEHOLDERS,
        ONBOARDING_PATH => ONBOARDING_PLACEHOLDERS,
        WORK_STATE_PATH => WORK_STATE_PLACEHOLDERS,
        FIELD_SUGGESTIONS_PATH => FIELD_SUGGESTIONS_PLACEHOLDERS,
        RESEARCH_PATH => RESEARCH_PLACEHOLDERS,
        PERSON_RESEARCH_PATH => PERSON_RESEARCH_PLACEHOLDERS,
        PARTICIPANT_SELECTION_PATH => PARTICIPANT_SELECTION_PLACEHOLDERS,
        PERSPECTIVE_PATH => PERSPECTIVE_PLACEHOLDERS,
        SCENE_PATH => SCENE_PLACEHOLDERS,
        LITERATURE_PATH => LITERATURE_PLACEHOLDERS,
        _ when path.StartsWith(RESULTS_FOLDER, StringComparison.Ordinal) => RESULT_PLACEHOLDERS,
        _ => NO_PLACEHOLDERS
    };

    /// <summary>
    /// Reads the texts of the system prompt of a step.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="addressForm">How the model addresses the person.</param>
    /// <param name="overrideDirectory">The folder whose files replace the prompts, or null while the person does not allow it.</param>
    /// <param name="simulation">The mode of the simulation in effect, which only the step "Test situation" reads, see BflEffectiveSimulation.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The texts, which BflPromptComposer puts together.</returns>
    /// <exception cref="FileNotFoundException">The app comes without one of the files.</exception>
    /// <exception cref="BflPromptOverrideException">A file which replaces a prompt contains a placeholder which the lab does not fill in it.</exception>
    public static async Task<BflPromptParts> LoadPartsAsync(BflStep step, AddressForm addressForm, string? overrideDirectory = null, BflSimulationMode simulation = BflSimulationMode.GENERIC, CancellationToken token = default) => new(
        await ReadAsync(CORE_PATH, overrideDirectory, token),
        await ReadAsync(KNOWLEDGE_PATH, overrideDirectory, token),
        await ReadAsync(StepPath(step), overrideDirectory, token),
        await ReadAsync(AddressPath(addressForm), overrideDirectory, token),
        await ReadAsync(ORGANIZATION_RULES_PATH, overrideDirectory, token),
        await ReadSimulationAsync(step, simulation, overrideDirectory, token));

    /// <summary>
    /// Reads how the chat of a step plays people from the research: the rules of every simulation, followed by the
    /// description of its mode.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="simulation">The mode of the simulation in effect.</param>
    /// <param name="overrideDirectory">The folder whose files replace the prompts, or null while the person does not allow it.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The text; empty for every step but "Test situation", and for generic counterparts.</returns>
    private static async Task<string> ReadSimulationAsync(BflStep step, BflSimulationMode simulation, string? overrideDirectory, CancellationToken token)
    {
        if (step is not BflStep.TEST_SITUATION || !simulation.HasPeople)
            return string.Empty;

        var rules = await ReadAsync(PERSONA_PATH, overrideDirectory, token);
        var mode = await ReadAsync(SimulationPath(simulation), overrideDirectory, token);
        return $"{rules.Trim()}\n\n{mode.Trim()}";
    }

    /// <summary>
    /// Reads the texts of the system prompt of the conversation about whether the lab fits a task.
    /// </summary>
    /// <param name="addressForm">How the model addresses the person.</param>
    /// <param name="overrideDirectory">The folder whose files replace the prompts, or null while the person does not allow it.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The texts, which BflPromptComposer puts together.</returns>
    /// <exception cref="FileNotFoundException">The app comes without one of the files.</exception>
    /// <exception cref="BflPromptOverrideException">A file which replaces a prompt contains a placeholder which the lab does not fill in it.</exception>
    public static async Task<BflOnboardingPromptParts> LoadOnboardingPartsAsync(AddressForm addressForm, string? overrideDirectory = null, CancellationToken token = default) => new(
        await ReadAsync(ONBOARDING_PATH, overrideDirectory, token),
        await ReadAsync(AddressPath(addressForm), overrideDirectory, token),
        await ReadAsync(ONBOARDING_ORGANIZATION_RULES_PATH, overrideDirectory, token));

    /// <summary>
    /// Reads the texts of the system prompt of a research agent.
    /// </summary>
    /// <param name="topic">The topic of the research.</param>
    /// <param name="overrideDirectory">The folder whose files replace the prompts, or null while the person does not allow it.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The texts, which BflPromptComposer puts together.</returns>
    /// <exception cref="FileNotFoundException">The app comes without one of the files.</exception>
    /// <exception cref="BflPromptOverrideException">A file which replaces a prompt contains a placeholder which the lab does not fill in it.</exception>
    public static async Task<BflResearchPromptParts> LoadResearchPartsAsync(BflResearchTopic topic, string? overrideDirectory = null, CancellationToken token = default) => new(
        await ReadAsync(RESEARCH_PATH, overrideDirectory, token),
        await ReadAsync(ResearchTopicPath(topic), overrideDirectory, token));

    /// <summary>
    /// Reads the texts of the system prompt of an agent of the research on a person.
    /// </summary>
    /// <param name="stage">The stage of the research.</param>
    /// <param name="overrideDirectory">The folder whose files replace the prompts, or null while the person does not allow it.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The texts, which BflPromptComposer puts together; the task of the stage is the topic.</returns>
    /// <exception cref="FileNotFoundException">The app comes without one of the files.</exception>
    /// <exception cref="BflPromptOverrideException">A file which replaces a prompt contains a placeholder which the lab does not fill in it.</exception>
    public static async Task<BflResearchPromptParts> LoadPersonResearchPartsAsync(BflPersonResearchStage stage, string? overrideDirectory = null, CancellationToken token = default) => new(
        await ReadAsync(PERSON_RESEARCH_PATH, overrideDirectory, token),
        await ReadAsync(PersonResearchStagePath(stage), overrideDirectory, token));

    /// <summary>
    /// Reads a file of the lab's prompts: the file which replaces it, if there is one, or else the file which comes
    /// with the app.
    /// </summary>
    /// <param name="path">The file, one of the paths of this class.</param>
    /// <param name="overrideDirectory">The folder whose files replace the prompts, or null while the person does not allow it.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The text of the file.</returns>
    /// <exception cref="FileNotFoundException">The app comes without the file, or the file is empty.</exception>
    /// <exception cref="BflPromptOverrideException">The file which replaces the prompt contains a placeholder which the lab does not fill in it.</exception>
    public static async Task<string> ReadAsync(string path, string? overrideDirectory = null, CancellationToken token = default)
    {
        if (overrideDirectory is not null && await BflPromptOverrides.TryReadAsync(overrideDirectory, path, token) is { } replacement)
            return replacement;

        return await ReadBuiltInAsync(path, token);
    }

    /// <summary>
    /// Reads a file of the lab's prompts as it comes with the app.
    /// </summary>
    /// <param name="path">The file, one of the paths of this class.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The text of the file.</returns>
    /// <exception cref="FileNotFoundException">The app comes without the file, or the file is empty.</exception>
    public static async Task<string> ReadBuiltInAsync(string path, CancellationToken token = default)
    {
        var text = await AppResources.ReadTextAsync(path, token);
        if (string.IsNullOrWhiteSpace(text))
            throw new FileNotFoundException("The BeyondFacts Lab misses one of its prompts.", path);

        return text;
    }
}