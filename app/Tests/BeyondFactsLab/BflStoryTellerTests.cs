using AIStudio.Assistants.BeyondFactsLab;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks how the BeyondFacts Lab puts a story together and asks for it.
/// </summary>
[TestFixture]
public sealed class BflStoryTellerTests
{
    private static readonly DateTimeOffset CREATED_AT_UTC = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static readonly BflLiteratureAnswer LITERATURE = new("Anna Beispiel", "Nachtschichten", "https://example.org/nachtschichten", "Eine Tochter pflegt ihre Mutter.", "Die Nacht gehört mir nicht mehr.");

    [Test]
    public void ATextWithACheckedSourceIsToldAsLiterature()
    {
        var search = new BflLiteratureSearch("Pflege im Alter", ["Erfahrungsbericht pflegende Angehörige"], [new() { Title = "Nachtschichten", Url = LITERATURE.Url }], LITERATURE);
        var story = BflStoryTeller.StoryOf("Pflegende Angehörige", search, "Eine fiktive Szene.", CREATED_AT_UTC);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(story.Kind, Is.EqualTo(BflStoryKind.LITERATURE));
            Assert.That(story.SearchOutcome, Is.EqualTo(BflStorySearchOutcome.VERIFIED_SOURCE));
            Assert.That(story.Text, Is.EqualTo(LITERATURE.Story));
            Assert.That(story.Author, Is.EqualTo(LITERATURE.Author));
            Assert.That(story.Work, Is.EqualTo(LITERATURE.Work));
            Assert.That(story.Url, Is.EqualTo(LITERATURE.Url));
            Assert.That(story.Quote, Is.EqualTo(LITERATURE.Quote));
            Assert.That(story.Perspective, Is.EqualTo("Pflegende Angehörige"));
            Assert.That(story.SearchedEventTopic, Is.EqualTo("Pflege im Alter"));
            Assert.That(story.SearchQueries, Is.EqualTo(new[] { "Erfahrungsbericht pflegende Angehörige" }));
            Assert.That(story.Pages.Single().Url, Is.EqualTo(LITERATURE.Url));
            Assert.That(story.CreatedAtUtc, Is.EqualTo(CREATED_AT_UTC));
            Assert.That(story.Id, Is.Not.EqualTo(Guid.Empty));
        }
    }

    [Test]
    public void WithoutACheckedSourceTheSceneKeepsWhatLeftForTheSearch()
    {
        var search = new BflLiteratureSearch("Pflege im Alter", ["Erfahrungsbericht pflegende Angehörige"], [new() { Title = "Ein Forum", Url = "https://example.org/forum" }], null);
        var story = BflStoryTeller.StoryOf("Pflegende Angehörige", search, "Eine fiktive Szene.", CREATED_AT_UTC);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(story.Kind, Is.EqualTo(BflStoryKind.FICTIONAL_SCENE));
            Assert.That(story.SearchOutcome, Is.EqualTo(BflStorySearchOutcome.NO_VERIFIED_SOURCE));
            Assert.That(story.Text, Is.EqualTo("Eine fiktive Szene."));
            Assert.That(story.Author, Is.Empty);
            Assert.That(story.Url, Is.Empty);
            Assert.That(story.Quote, Is.Empty);
            Assert.That(story.SearchedEventTopic, Is.EqualTo("Pflege im Alter"));
            Assert.That(story.SearchQueries, Is.EqualTo(new[] { "Erfahrungsbericht pflegende Angehörige" }));
            Assert.That(story.Pages.Single().Url, Is.EqualTo("https://example.org/forum"));
        }
    }

    [Test]
    public void ASceneWithoutASearchSentNothing()
    {
        var story = BflStoryTeller.StoryOf("Pflegende Angehörige", null, "Eine fiktive Szene.", CREATED_AT_UTC);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(story.Kind, Is.EqualTo(BflStoryKind.FICTIONAL_SCENE));
            Assert.That(story.SearchOutcome, Is.EqualTo(BflStorySearchOutcome.NOT_SEARCHED));
            Assert.That(story.WasSearched, Is.False);
            Assert.That(story.SearchedEventTopic, Is.Empty);
            Assert.That(story.SearchQueries, Is.Empty);
            Assert.That(story.Pages, Is.Empty);
        }
    }

    [Test]
    public async Task EveryRequestNamesSectionsOfItsPrompt()
    {
        using (Assert.EnterMultipleScope())
        {
            await AssertNamesSectionsAsync(BflPromptLibrary.PERSPECTIVE_PATH, BflStoryTeller.PERSPECTIVE_REQUEST, "Rolle", "Regeln", "Form");
            await AssertNamesSectionsAsync(BflPromptLibrary.SCENE_PATH, BflStoryTeller.SCENE_REQUEST, "Rolle", "Regeln", "Form");
            await AssertNamesSectionsAsync(BflPromptLibrary.LITERATURE_PATH, BflStoryTeller.LITERATURE_REQUEST, "Vorgehen", "Regeln", "Form");
        }
    }

    [Test]
    public async Task ThePromptsKnowTheAnswersWhichDecline()
    {
        var scene = await BflPromptLibrary.ReadAsync(BflPromptLibrary.SCENE_PATH);
        var literature = await BflPromptLibrary.ReadAsync(BflPromptLibrary.LITERATURE_PATH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scene, Does.Contain($"„{BflStoryAnswer.NO_SCENE}“"));
            Assert.That(literature, Does.Contain($"„{BflStoryAnswer.NO_SOURCE}“"));
            Assert.That(literature, Does.Contain($"„{BflStoryAnswer.NO_QUOTE}“"));
        }
    }

    /// <summary>
    /// Checks that a request names sections of its prompt, which the prompt has.
    /// </summary>
    /// <param name="path">The prompt.</param>
    /// <param name="request">The request.</param>
    /// <param name="sections">The headings of the sections.</param>
    private static async Task AssertNamesSectionsAsync(string path, string request, params string[] sections)
    {
        // A section may open the prompt:
        var prompt = $"\n{(await BflPromptLibrary.ReadAsync(path)).ReplaceLineEndings("\n")}";
        foreach (var section in sections)
        {
            Assert.That(request, Does.Contain($"„{section}“"), path);
            Assert.That(prompt, Does.Contain($"\n# {section}\n"), path);
        }
    }
}