using AIStudio.Assistants.BeyondFactsLab;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks what the requests of the window "Another reality" of the BeyondFacts Lab receive: the suggestion of a
/// perspective and the scene know the topics of the appearance, the search for literature only the perspective and the
/// public topic of the event, and none of them anything the person confided.
/// </summary>
[TestFixture]
public sealed class BflStoryPromptTests
{
    private const string PERSPECTIVE = "MARKER-perspective";

    /// <summary>
    /// The fields whose values a scene and the suggestion of a perspective learn.
    /// </summary>
    private static readonly string[] STORY_CONTEXT_FIELDS = [BflFieldCatalog.EVENT_TOPIC, BflFieldCatalog.CONTRIBUTION_TOPIC, BflFieldCatalog.CONTRIBUTION_SUMMARY];

    [Test]
    public void TheStoriesHaveNoPlaceForMaterialWorkStatesOrConversations()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflPromptLibrary.PlaceholdersOf(BflPromptLibrary.PERSPECTIVE_PATH), Is.EquivalentTo(new[] { BflPromptTemplate.RESPONSE_LANGUAGE, BflPromptTemplate.STORY_CONTEXT, BflPromptTemplate.EARLIER_PERSPECTIVES }));
            Assert.That(BflPromptLibrary.PlaceholdersOf(BflPromptLibrary.SCENE_PATH), Is.EquivalentTo(new[] { BflPromptTemplate.RESPONSE_LANGUAGE, BflPromptTemplate.PERSPECTIVE, BflPromptTemplate.STORY_CONTEXT }));
            Assert.That(BflPromptLibrary.PlaceholdersOf(BflPromptLibrary.LITERATURE_PATH), Is.EquivalentTo(new[] { BflPromptTemplate.RESPONSE_LANGUAGE, BflPromptTemplate.TOOL_CALLS, BflPromptTemplate.PERSPECTIVE, BflPromptTemplate.EVENT_TOPIC }));
            Assert.That(BflPromptLibrary.AllPaths, Does.Contain(BflPromptLibrary.PERSPECTIVE_PATH).And.Contain(BflPromptLibrary.SCENE_PATH).And.Contain(BflPromptLibrary.LITERATURE_PATH));
        }
    }

    [Test]
    public async Task ASceneKnowsOnlyThePerspectiveAndTheTopicsOfTheAppearance()
    {
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.SCENE_PATH);
        var prompt = BflPromptComposer.ComposeScene(template, FormsWithAMarkerInEveryField(), PERSPECTIVE, "Deutsch");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prompt, Does.Contain(PERSPECTIVE));
            foreach (var field in TextFields())
            {
                if (STORY_CONTEXT_FIELDS.Contains(field.Id))
                    Assert.That(prompt, Does.Contain(Marker(field)), field.Id);
                else
                    Assert.That(prompt, Does.Not.Contain(Marker(field)), field.Id);
            }
        }
    }

    [Test]
    public async Task TheSuggestionOfAPerspectiveKnowsTheTopicsAndThePerspectivesSoFar()
    {
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.PERSPECTIVE_PATH);
        var stories = new BflStoryCollection { Stories = [Story("Pflegende Angehörige", 0)] };
        var prompt = BflPromptComposer.ComposePerspectiveSuggestion(template, FormsWithAMarkerInEveryField(), stories, "Deutsch");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prompt, Does.Contain("- Pflegende Angehörige"));
            foreach (var field in TextFields())
            {
                if (STORY_CONTEXT_FIELDS.Contains(field.Id) || field.Id is BflFieldCatalog.OTHER_PERSPECTIVES)
                    Assert.That(prompt, Does.Contain(Marker(field)), field.Id);
                else
                    Assert.That(prompt, Does.Not.Contain(Marker(field)), field.Id);
            }
        }
    }

    [Test]
    public async Task TheSearchForLiteratureReceivesOnlyThePerspectiveAndTheTopicOfTheEvent()
    {
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.LITERATURE_PATH);
        var forms = FormsWithAMarkerInEveryField();
        var prompt = BflPromptComposer.ComposeLiterature(template, PERSPECTIVE, BflPromptComposer.StorySearchTopicOf(forms), "Deutsch");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflPromptComposer.StorySearchTopicOf(forms), Is.EqualTo($"MARKER-{BflFieldCatalog.EVENT_TOPIC}"));
            Assert.That(prompt, Does.Contain(PERSPECTIVE));
            foreach (var field in TextFields())
            {
                if (field.Id is BflFieldCatalog.EVENT_TOPIC)
                    Assert.That(prompt, Does.Contain(Marker(field)), field.Id);
                else
                    Assert.That(prompt, Does.Not.Contain(Marker(field)), field.Id);
            }
        }
    }

    [Test]
    public async Task TheSearchForLiteratureOfAnEventWhichIsNotPublicReceivesOnlyThePerspective()
    {
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.LITERATURE_PATH);
        var forms = FormsWithAMarkerInEveryField();
        forms[BflStep.FRAMEWORK].SetChoices(BflFieldCatalog.FIELDS.Single(field => field.Id == BflFieldCatalog.EVENT_VISIBILITY), [BflFieldCatalog.EVENT_NOT_PUBLIC]);
        var topic = BflPromptComposer.StorySearchTopicOf(forms);
        var prompt = BflPromptComposer.ComposeLiterature(template, PERSPECTIVE, topic, "Deutsch");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(topic, Is.Empty);
            Assert.That(prompt, Does.Contain(PERSPECTIVE));
            Assert.That(prompt.Replace(PERSPECTIVE, string.Empty, StringComparison.Ordinal), Does.Not.Contain("MARKER-"));
            Assert.That(prompt, Does.Contain("Du kennst das Thema der Veranstaltung nicht."));
        }
    }

    [TestCase("„Desinformation, Radikalisierung und gesellschaftliche Polarisierung“", "Desinformation, Radikalisierung und gesellschaftliche Polarisierung")]
    [TestCase("\"Children's health after the pandemic\"", "Children's health after the pandemic")]
    [TestCase("»Wissenschaft im Dialog«", "Wissenschaft im Dialog")]
    [TestCase("  „ Klimaschutz im Gegenwind “  ", "Klimaschutz im Gegenwind")]
    [TestCase("„Fakten“ und „Gefühle“", "„Fakten“ und „Gefühle“")]
    [TestCase("„Klimaschutz im Gegenwind", "„Klimaschutz im Gegenwind")]
    [TestCase("Fachgespräch zum Thema „Gemeinwohl-Ökonomie“", "Fachgespräch zum Thema „Gemeinwohl-Ökonomie“")]
    public void TheSearchReceivesTheTopicWithoutQuotationMarksAroundIt(string entered, string expected)
    {
        var form = new BflStepFormData();
        form.Set(BflFieldCatalog.EVENT_TOPIC, entered);
        var topic = BflPromptComposer.StorySearchTopicOf(new Dictionary<BflStep, BflStepFormData> { [BflStep.FRAMEWORK] = form });
        var prompt = BflPromptComposer.ComposeLiterature("{{EVENT_TOPIC}}", PERSPECTIVE, topic, "Deutsch");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(topic, Is.EqualTo(expected));
            Assert.That(prompt, Does.Contain($"<thema>\n{expected}\n</thema>"));
        }
    }

    [Test]
    public void NothingThePersonConfidedReachesAnyStory()
    {
        var forms = FormsWithAMarkerInEveryField();
        var stories = new BflStoryCollection { Stories = [Story("Pflegende Angehörige", 0)] };
        var personal = BflFieldCatalog.FIELDS.Where(field => field.IsPersonalDisclosure).ToList();
        string[] prompts =
        [
            BflPromptComposer.ComposePerspectiveSuggestion(AllPlaceholdersOf(BflPromptLibrary.PERSPECTIVE_PATH), forms, stories, "Deutsch"),
            BflPromptComposer.ComposeScene(AllPlaceholdersOf(BflPromptLibrary.SCENE_PATH), forms, PERSPECTIVE, "Deutsch"),
            BflPromptComposer.ComposeLiterature(AllPlaceholdersOf(BflPromptLibrary.LITERATURE_PATH), PERSPECTIVE, BflPromptComposer.StorySearchTopicOf(forms), "Deutsch")
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(personal, Is.Not.Empty);
            foreach (var prompt in prompts)
            {
                Assert.That(prompt, Does.Not.Contain("{{"));
                foreach (var field in personal)
                    Assert.That(prompt, Does.Not.Contain(Marker(field)), field.Id);
            }
        }
    }

    [Test]
    public void APerspectiveWithLineBreaksReachesThePromptInOneLine()
    {
        var prompt = BflPromptComposer.ComposeScene("{{PERSPECTIVE}}", new Dictionary<BflStep, BflStepFormData>(), "  Pflegende\nAngehörige\r\nauf dem Land  ", "Deutsch");

        Assert.That(prompt, Is.EqualTo("Pflegende Angehörige auf dem Land"));
    }

    [Test]
    public void EachEarlierPerspectiveIsListedOnceTheNewestFirst()
    {
        var stories = new BflStoryCollection { Stories = [Story("Pflegende Angehörige", 0), Story("Landwirt*innen", 5), Story("pflegende angehörige", 10)] };
        var prompt = BflPromptComposer.ComposePerspectiveSuggestion("{{EARLIER_PERSPECTIVES}}", new Dictionary<BflStep, BflStepFormData>(), stories, "Deutsch");

        Assert.That(prompt, Is.EqualTo("Die Person hat Geschichten aus diesen Perspektiven gelesen:\n- pflegende angehörige\n- Landwirt*innen"));
    }

    [Test]
    public void WithoutEarlierPerspectivesTheSuggestionLearnsThat()
    {
        var prompt = BflPromptComposer.ComposePerspectiveSuggestion("{{EARLIER_PERSPECTIVES}}", new Dictionary<BflStep, BflStepFormData>(), new BflStoryCollection(), "Deutsch");

        Assert.That(prompt, Is.EqualTo("Die Person hat noch keine Geschichte gelesen und keine anderen Perspektiven notiert."));
    }

    [Test]
    public void WithoutDetailsAboutTheTopicTheSceneLearnsThat()
    {
        var prompt = BflPromptComposer.ComposeScene("{{STORY_CONTEXT}}", new Dictionary<BflStep, BflStepFormData>(), PERSPECTIVE, "Deutsch");

        Assert.That(prompt, Is.EqualTo("Die Person hat noch keine Angaben zum Thema gemacht."));
    }

    [Test]
    public async Task TheSearchForLiteratureKnowsItsBudgetOfToolCalls()
    {
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.LITERATURE_PATH);
        var prompt = BflPromptComposer.ComposeLiterature(template, PERSPECTIVE, string.Empty, "Deutsch");

        Assert.That(prompt, Does.Contain($"höchstens {ToolSelectionRules.DEFAULT_MAX_TOOL_CALLS} Werkzeugaufrufe"));
    }

    [Test]
    public async Task TheSearchForLiteratureAsksForTheSectionsAndTheLimitOfAQuote()
    {
        var template = (await BflPromptLibrary.ReadAsync(BflPromptLibrary.LITERATURE_PATH)).ReplaceLineEndings("\n");

        using (Assert.EnterMultipleScope())
        {
            foreach (var key in new[] { "AUTHOR", "WORK", "URL", "STORY", "QUOTE" })
                Assert.That(template, Does.Contain($"\n## [{key}]\n"), key);

            Assert.That(template, Does.Contain($"höchstens {BflStory.MAX_QUOTE_CHARACTERS} Zeichen"));
        }
    }

    /// <summary>
    /// Builds a template which holds every placeholder of a prompt, one per line.
    /// </summary>
    /// <param name="path">The prompt.</param>
    private static string AllPlaceholdersOf(string path) => string.Join("\n", BflPromptLibrary.PlaceholdersOf(path).Select(name => $"{{{{{name}}}}}"));

    private static BflStory Story(string perspective, int minutes) => new()
    {
        Id = Guid.NewGuid(),
        Kind = BflStoryKind.FICTIONAL_SCENE,
        Perspective = perspective,
        Text = "Eine fiktive Szene.",
        CreatedAtUtc = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero).AddMinutes(minutes)
    };

    private static IEnumerable<BflFieldDefinition> TextFields() => BflFieldCatalog.FIELDS.Where(field => field.Kind is not (BflFieldKind.CHOICE or BflFieldKind.MULTI_CHOICE));

    private static string Marker(BflFieldDefinition field) => $"MARKER-{field.Id}";

    private static Dictionary<BflStep, BflStepFormData> FormsWithAMarkerInEveryField()
    {
        var forms = BflStep.All.ToDictionary(step => step, _ => new BflStepFormData());
        foreach (var field in TextFields())
            forms[field.Step].Set(field.Id, Marker(field));

        foreach (var field in BflFieldCatalog.FIELDS.Where(field => field.Kind is BflFieldKind.CHOICE or BflFieldKind.MULTI_CHOICE))
            forms[field.Step].SetChoices(field, [field.Options[0].Id]);

        return forms;
    }
}