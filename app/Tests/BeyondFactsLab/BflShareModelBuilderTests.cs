using System.Globalization;

using AIStudio.Assistants.BeyondFactsLab;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks what a session shared with the research team of the BeyondFacts Lab holds, before anonymizing it.
/// </summary>
/// <remarks>
/// The research team learns how the person worked with the lab. Whatever points to the person or to the event stays
/// out: the name of the preparation, the material, the research, the fields which pin down the event, and personal
/// disclosures unless the person includes them.
/// </remarks>
[TestFixture]
public sealed class BflShareModelBuilderTests
{
    private static readonly DateTimeOffset NOW = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void TheFieldsWhichPinDownTheEventStayOut()
    {
        var forms = Forms();
        forms[BflStep.FRAMEWORK].Set(BflFieldCatalog.FORMAT, "Podium-4711");
        forms[BflStep.FRAMEWORK].Set(BflFieldCatalog.EVENT_DATE, "DATUM-4711");
        forms[BflStep.FRAMEWORK].Set(BflFieldCatalog.EVENT_LOCATION, "ORT-4711");
        forms[BflStep.FRAMEWORK].Set(BflFieldCatalog.EVENT_LINK, "https://example.org/LINK-4711");

        var session = Build(forms: forms);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Contain("Podium-4711"));
            Assert.That(session, Does.Not.Contain("DATUM-4711"));
            Assert.That(session, Does.Not.Contain("ORT-4711"));
            Assert.That(session, Does.Not.Contain("LINK-4711"));
        }
    }

    [Test]
    public void TheLinkDateAndPlaceOfTheEventAreTheFieldsWhichPinItDown()
    {
        var identifying = BflFieldCatalog.FIELDS.Where(field => field.IdentifiesEvent).Select(field => field.Id);
        string[] expected = [BflFieldCatalog.EVENT_DATE, BflFieldCatalog.EVENT_LOCATION, BflFieldCatalog.EVENT_LINK];
        Assert.That(identifying, Is.EquivalentTo(expected));
    }

    [Test]
    public void TheMaterialAppearsOnlyAsItsCount()
    {
        var materials = new List<BflMaterial>
        {
            new() { MaterialId = Guid.NewGuid(), Name = "Entwurf-Schmidt-4711.pdf", Kind = BflMaterialKind.DOCUMENT, AddedAtUtc = NOW },
            new() { MaterialId = Guid.NewGuid(), Name = "Probe-4711.m4a", Kind = BflMaterialKind.RECORDING, AddedAtUtc = NOW },
            new() { MaterialId = Guid.NewGuid(), Name = "Folie-4711.png", Kind = BflMaterialKind.DOCUMENT, AddedAtUtc = NOW },
        };

        var session = Build(materials: materials);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Not.Contain("4711"));
            Assert.That(session, Does.Contain("2 documents, 1 recordings, 0 images"));
        }
    }

    [Test]
    public void PersonalDisclosuresStayOutUnlessThePersonIncludesThem()
    {
        var forms = Forms();
        forms[BflStep.VALUES_AND_PERSPECTIVES].Set(BflFieldCatalog.PERSONAL_CONCERN, "FELD-PERSÖNLICH-4711");
        forms[BflStep.VALUES_AND_PERSPECTIVES].Set(BflFieldCatalog.VALUES_AND_CONCERNS, "Gerechtigkeit");
        var workStates = new Dictionary<BflStep, BflWorkState>();
        Confirm(workStates, BflStep.VALUES_AND_PERSPECTIVES, new() { ["VALUES"] = "Offenheit", ["PERSONAL_INVOLVEMENT"] = "STAND-PERSÖNLICH-4711" });
        var conversations = new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>
        {
            [BflStep.VALUES_AND_PERSPECTIVES] = [new(true, "GESPRÄCH-PERSÖNLICH-4711")],
        };

        var without = Build(forms: forms, workStates: workStates, conversations: conversations);
        var with = Build(forms: forms, workStates: workStates, conversations: conversations, includePersonalDisclosures: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(without, Does.Not.Contain("PERSÖNLICH-4711"));
            Assert.That(without, Does.Contain("Gerechtigkeit"));
            Assert.That(without, Does.Contain("Offenheit"));
            Assert.That(with, Does.Contain("FELD-PERSÖNLICH-4711"));
            Assert.That(with, Does.Contain("STAND-PERSÖNLICH-4711"));
            Assert.That(with, Does.Contain("GESPRÄCH-PERSÖNLICH-4711"));
        }
    }

    [Test]
    public void AConversationOfAStepWithoutPersonalDisclosuresAppearsWithItsSpeakers()
    {
        var conversations = new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>
        {
            [BflStep.KNOWLEDGE] = [new(true, "Frage-4711"), new(false, "Antwort-4711")],
        };

        var session = Build(conversations: conversations);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Contain("**Person:**\n\nFrage-4711\n"));
            Assert.That(session, Does.Contain("**Lab:**\n\nAntwort-4711\n"));
        }
    }

    [Test]
    public void ChoicesAppearWithTheLabelsOfTheirOptions()
    {
        var forms = Forms();
        forms[BflStep.FRAMEWORK].Set(BflFieldCatalog.EVENT_VISIBILITY, BflFieldCatalog.EVENT_NOT_PUBLIC);
        var goals = BflFieldCatalog.FIELDS.Single(field => field.Id == BflFieldCatalog.GOAL_DIRECTIONS);
        forms[BflStep.GOALS_AND_ROLE].SetChoices(goals, [BflFieldCatalog.GOAL_INFORM, BflFieldCatalog.GOAL_MODERATE]);

        var session = Build(forms: forms);
        var visibility = BflFieldCatalog.FIELDS.Single(field => field.Id == BflFieldCatalog.EVENT_VISIBILITY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Contain(visibility.Options.Single(option => option.Id == BflFieldCatalog.EVENT_NOT_PUBLIC).Label));
            Assert.That(session, Does.Contain($"{goals.Options[0].Label}, {goals.Options[1].Label}"));
            Assert.That(session, Does.Not.Contain(BflFieldCatalog.EVENT_NOT_PUBLIC));
            Assert.That(session, Does.Not.Contain(BflFieldCatalog.GOAL_INFORM));
        }
    }

    [Test]
    public void DraftsAndTheReflectionFolderNeverAppear()
    {
        var workStates = new Dictionary<BflStep, BflWorkState>
        {
            [BflStep.KNOWLEDGE] = new() { Draft = new(StringComparer.Ordinal) { ["ESTABLISHED"] = "ENTWURF-4711" } },
        };

        var results = new Dictionary<BflResultKind, BflResult>
        {
            [BflResultKind.POSITION_PAPER] = new() { Draft = new() { Text = "MATERIAL-ENTWURF-4711" } },
            [BflResultKind.REFLECTION_FOLDER] = new() { Confirmed = new() { Text = "MAPPE-4711" } },
        };

        Assert.That(Build(workStates: workStates, results: results), Does.Not.Contain("4711"));
    }

    [Test]
    public void TheConfirmedMaterialsOfTheLabAppearInTheLastStep()
    {
        var results = new Dictionary<BflResultKind, BflResult>
        {
            [BflResultKind.POSITION_PAPER] = new() { Confirmed = new() { Text = "Position-4711" } },
        };

        var session = Build(results: results);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Contain($"### {BflResultKind.POSITION_PAPER.Title}\n\nPosition-4711\n"));
            Assert.That(session.IndexOf("Position-4711", StringComparison.Ordinal), Is.GreaterThan(session.IndexOf($"## {BflStep.RESULTS.Title}\n", StringComparison.Ordinal)));
        }
    }

    [Test]
    public void TheTopicsOfTheResearchAppearByTheirTitles()
    {
        var session = Build(researchTopics: [BflResearchTopic.DEBATE, BflResearchTopic.EVENT]);
        Assert.That(session, Does.Contain($"{BflResearchTopic.EVENT.Title}, {BflResearchTopic.DEBATE.Title}"));
    }

    [Test]
    public void TheNumberOfThePeopleResearchedInDepthAppears()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Build(researchedPeople: 3), Does.Contain("- **People researched in depth:** 3\n"));
            Assert.That(Build(), Does.Contain("- **People researched in depth:** 0\n"));
        }
    }

    [Test]
    public void TheSimulationAppearsWithItsModeAndTheNumberOfPeopleButNoNames()
    {
        var research = new BflPersonResearch { Name = "Eva Klein" };
        research.Set(BflPersonResearchStage.POSITIONS, new BflResearch { Text = "Positionen", CreatedAtUtc = NOW });
        var simulation = new BflEffectiveSimulation(BflSimulationMode.PANEL_DISCUSSION, [new BflSimulatedPerson(new() { Name = "Eva Klein" }, research)]);

        var withPeople = Build(simulation: simulation);
        var generic = Build();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withPeople, Does.Contain($"- **Simulation in the test situation:** {BflSimulationMode.PANEL_DISCUSSION.Title} (1 simulated)\n"));
            Assert.That(withPeople, Does.Not.Contain("Eva Klein"));
            Assert.That(generic, Does.Contain($"- **Simulation in the test situation:** {BflSimulationMode.GENERIC.Title}\n"));
        }
    }

    [Test]
    public void EveryStepAppearsInItsOrder()
    {
        var session = Build();
        var positions = BflStep.All.Select(step => session.IndexOf($"## {step.Title}\n", StringComparison.Ordinal)).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(positions, Has.All.GreaterThanOrEqualTo(0));
            Assert.That(positions, Is.Ordered);
        }
    }

    [Test]
    public void EveryLineEndsWithLf()
    {
        var forms = Forms();
        forms[BflStep.KNOWLEDGE].Set(BflFieldCatalog.CORE_THESES, "Erste\r\nZweite");
        var conversations = new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>
        {
            [BflStep.KNOWLEDGE] = [new(false, "Eins\r\nZwei")],
        };

        Assert.That(Build(forms: forms, conversations: conversations), Does.Not.Contain("\r"));
    }

    [Test]
    public async Task TheCardSortIsSharedWithTheNamesThePersonSaw()
    {
        var deck = await BflValueDeck.LoadAsync(CultureInfo.GetCultureInfo("en"));
        var forms = Forms();
        var cardSort = new BflCardSort();
        cardSort.Sort("honesty", BflValueCategory.ESPECIALLY_IMPORTANT);
        var curiosity = cardSort.AddOwnValue("Curiosity", "Ask questions")!;
        cardSort.ChooseFocus(["honesty", curiosity.Id]);
        forms[BflStep.VALUES_AND_PERSPECTIVES].CardSort = cardSort;

        var session = Build(forms: forms, valueDeck: deck);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Contain("**Card sort:**\n\n- **Honesty:** Especially important\n"));
            Assert.That(session, Does.Contain($"- **Safety:** {BflValueCategory.NONE.Title}\n"));
            Assert.That(session, Does.Contain("- **Own values:** Curiosity (Ask questions)\n"));
            Assert.That(session, Does.Contain("- **To look at more closely:** Honesty, Curiosity\n"));
        }
    }

    [Test]
    public async Task AnUntouchedCardSortIsNotShared()
    {
        var deck = await BflValueDeck.LoadAsync(CultureInfo.GetCultureInfo("en"));
        var forms = Forms();
        forms[BflStep.VALUES_AND_PERSPECTIVES].CardSort = new();

        Assert.That(Build(forms: forms, valueDeck: deck), Does.Not.Contain("Card sort"));
    }

    [Test]
    public void TheStoriesAreSharedOnlyWithPersonalDisclosuresOtherwiseOnlyHowManyOfEachKind()
    {
        var stories = Stories();

        var without = Build(stories: stories);
        var with = Build(stories: stories, includePersonalDisclosures: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(without, Does.Contain("### Stories from other perspectives\n\n- **Summaries of published texts:** 1\n- **Fictional, AI-generated scenes:** 2\n"));
            Assert.That(without, Does.Not.Contain("PERSPEKTIVE-4711"));
            Assert.That(without, Does.Not.Contain("SZENE-4711"));
            Assert.That(without, Does.Not.Contain("ZUSAMMENFASSUNG-4711"));
            Assert.That(with, Does.Contain($"#### {BflStoryKind.FICTIONAL_SCENE.Label}\n\n- **Perspective:** PERSPEKTIVE-4711\n\nSZENE-4711-1\nSZENE-4711-2\n"));
            Assert.That(with, Does.Contain($"#### {BflStoryKind.LITERATURE.Label}\n\n- **Perspective:** Pflegende Angehörige\n- **Source:** AUTORIN-4711: WERK-4711\n\nZUSAMMENFASSUNG-4711\n"));
            Assert.That(with, Does.Contain("- **Web search:** found no text from this perspective whose source the lab could check\n"));
            Assert.That(with.IndexOf("SZENE-4711-1", StringComparison.Ordinal), Is.LessThan(with.IndexOf("ZUSAMMENFASSUNG-4711", StringComparison.Ordinal)), "The stories appear in the order the person read them.");
        }
    }

    [Test]
    public void TheStoriesAppearInTheStepValuesAndPerspectivesBeforeItsWorkState()
    {
        var session = Build(stories: Stories());
        var step = session.IndexOf($"## {BflStep.VALUES_AND_PERSPECTIVES.Title}\n", StringComparison.Ordinal);
        var stories = session.IndexOf("### Stories from other perspectives", StringComparison.Ordinal);
        var workState = session.IndexOf("### Confirmed work state", step, StringComparison.Ordinal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stories, Is.GreaterThan(step));
            Assert.That(stories, Is.LessThan(workState));
            Assert.That(session.IndexOf("### Stories from other perspectives", stories + 1, StringComparison.Ordinal), Is.EqualTo(-1), "Only the step 'Values and perspectives' holds the stories.");
        }
    }

    [Test]
    public void TheLinksAndTheTraceOfTheSearchAreNeverShared()
    {
        var session = Build(stories: Stories(), includePersonalDisclosures: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Not.Contain("LINK-4711"));
            Assert.That(session, Does.Not.Contain("ANFRAGE-4711"));
            Assert.That(session, Does.Not.Contain("SEITE-4711"));
            Assert.That(session, Does.Not.Contain("THEMA-4711"));
            Assert.That(session, Does.Not.Contain("ZITAT-4711"));
        }
    }

    [Test]
    public void WithoutStoriesTheSessionCountsNone()
    {
        var session = Build(includePersonalDisclosures: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(session, Does.Contain("- **Summaries of published texts:** 0\n- **Fictional, AI-generated scenes:** 0\n"));
            Assert.That(session, Does.Not.Contain("The stories themselves are left out"));
        }
    }

    [Test]
    public void StoriesWhichThisVersionCannotReadAreNamed()
    {
        var session = BflShareModelBuilder.Build(new BflShareInput(Forms(), new Dictionary<BflStep, BflWorkState>(), new Dictionary<BflResultKind, BflResult>(), new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>(), [], [], 0, true, "26.11.2", NOW, CultureInfo.InvariantCulture, null, null));

        Assert.That(session, Does.Contain("### Stories from other perspectives\n\n_AI Studio could not read the stories._\n"));
    }

    private static string Build(Dictionary<BflStep, BflStepFormData>? forms = null, IReadOnlyDictionary<BflStep, BflWorkState>? workStates = null, IReadOnlyDictionary<BflResultKind, BflResult>? results = null, IReadOnlyDictionary<BflStep, IReadOnlyList<BflConversationMessage>>? conversations = null, IReadOnlyList<BflMaterial>? materials = null, IReadOnlyCollection<BflResearchTopic>? researchTopics = null, int researchedPeople = 0, bool includePersonalDisclosures = false, BflValueDeck? valueDeck = null, BflEffectiveSimulation? simulation = null, BflStoryCollection? stories = null) => BflShareModelBuilder.Build(new BflShareInput(
        forms ?? Forms(),
        workStates ?? new Dictionary<BflStep, BflWorkState>(),
        results ?? new Dictionary<BflResultKind, BflResult>(),
        conversations ?? new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>(),
        materials ?? [],
        researchTopics ?? [],
        researchedPeople,
        includePersonalDisclosures,
        "26.11.2",
        NOW,
        CultureInfo.InvariantCulture,
        valueDeck,
        stories ?? new BflStoryCollection(),
        simulation));

    private static Dictionary<BflStep, BflStepFormData> Forms() => BflStep.All.ToDictionary(step => step, _ => new BflStepFormData());

    /// <summary>
    /// Gets a summary of a published text and two scenes, one of them told after the search found no source; the
    /// summary was read last.
    /// </summary>
    private static BflStoryCollection Stories() => new()
    {
        Stories =
        [
            new()
            {
                Id = Guid.NewGuid(),
                Kind = BflStoryKind.LITERATURE,
                Perspective = "Pflegende Angehörige",
                Text = "ZUSAMMENFASSUNG-4711",
                Author = "AUTORIN-4711",
                Work = "WERK-4711",
                Url = "https://example.org/LINK-4711",
                Quote = "ZITAT-4711",
                SearchOutcome = BflStorySearchOutcome.VERIFIED_SOURCE,
                SearchedEventTopic = "THEMA-4711",
                SearchQueries = ["ANFRAGE-4711"],
                Pages = [new() { Url = "https://example.org/SEITE-4711", Title = "SEITE-4711" }],
                CreatedAtUtc = NOW.AddMinutes(2),
            },
            new()
            {
                Id = Guid.NewGuid(),
                Kind = BflStoryKind.FICTIONAL_SCENE,
                Perspective = "PERSPEKTIVE-4711",
                Text = "SZENE-4711-1\r\nSZENE-4711-2",
                CreatedAtUtc = NOW,
            },
            new()
            {
                Id = Guid.NewGuid(),
                Kind = BflStoryKind.FICTIONAL_SCENE,
                Perspective = "Nachbarschaft",
                Text = "Eine weitere Szene.",
                SearchOutcome = BflStorySearchOutcome.NO_VERIFIED_SOURCE,
                SearchedEventTopic = "THEMA-4711",
                SearchQueries = ["ANFRAGE-4711"],
                CreatedAtUtc = NOW.AddMinutes(1),
            },
        ],
    };

    private static void Confirm(Dictionary<BflStep, BflWorkState> workStates, BflStep step, Dictionary<string, string> sections)
    {
        if (!workStates.TryGetValue(step, out var workState))
        {
            workState = new BflWorkState();
            workStates[step] = workState;
        }

        workState.Confirm(sections, BflStaleness.UpstreamRevisionsOf(step, workStates), BflStaleness.FingerprintOf(new BflStepFormData()), NOW);
    }
}