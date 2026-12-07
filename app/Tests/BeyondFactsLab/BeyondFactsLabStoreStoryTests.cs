using AIStudio.Assistants.BeyondFactsLab;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks how the BeyondFacts Lab stores the stories of the window "Another reality".
/// </summary>
[TestFixture]
public sealed class BeyondFactsLabStoreStoryTests
{
    private static readonly DateTimeOffset CREATED_AT_UTC = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private string dataDirectory = string.Empty;

    [SetUp]
    public void CreateDataDirectory()
    {
        this.dataDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-beyondfacts-lab-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.dataDirectory);
    }

    [TearDown]
    public void DeleteDataDirectory()
    {
        if (Directory.Exists(this.dataDirectory))
            Directory.Delete(this.dataDirectory, true);
    }

    [Test]
    public async Task APreparationWithoutStoriesHasNone()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");

        var stories = await store.LoadStoriesAsync(created.ProjectId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stories.Stories, Is.Empty);
            Assert.That(stories.PerspectiveDraft, Is.Empty);
            Assert.That(File.Exists(this.StoriesPath(created.ProjectId)), Is.False);
        }
    }

    [Test]
    public async Task AStoryIsStoredInTheFolderOfTheStepValuesAndPerspectives()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");
        var story = Literature();

        var changed = await store.AddStoryAsync(created.ProjectId, story);
        var loaded = (await this.CreateStore().LoadStoriesAsync(created.ProjectId)).Stories.Single();
        var json = await File.ReadAllTextAsync(this.StoriesPath(created.ProjectId));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.Id, Is.EqualTo(story.Id));
            Assert.That(loaded.Kind, Is.EqualTo(BflStoryKind.LITERATURE));
            Assert.That(loaded.Perspective, Is.EqualTo("Pflegende Angehörige"));
            Assert.That(loaded.Text, Is.EqualTo("Eine Tochter pflegt ihre Mutter und arbeitet nachts."));
            Assert.That(loaded.Author, Is.EqualTo("Anna Beispiel"));
            Assert.That(loaded.Work, Is.EqualTo("Nachtschichten"));
            Assert.That(loaded.Url, Is.EqualTo("https://example.org/nachtschichten"));
            Assert.That(loaded.Quote, Is.EqualTo("Die Nacht gehört mir nicht mehr."));
            Assert.That(loaded.SearchOutcome, Is.EqualTo(BflStorySearchOutcome.VERIFIED_SOURCE));
            Assert.That(loaded.SearchedEventTopic, Is.EqualTo("Pflege im Alter"));
            Assert.That(loaded.SearchQueries, Is.EqualTo(new[] { "Erfahrungsbericht pflegende Angehörige" }));
            Assert.That(loaded.Pages.Single().Url, Is.EqualTo("https://example.org/nachtschichten"));
            Assert.That(loaded.CreatedAtUtc, Is.EqualTo(CREATED_AT_UTC));
            Assert.That(json, Does.Contain("\"kind\": \"LITERATURE\""));
            Assert.That(json, Does.Contain("\"searchOutcome\": \"VERIFIED_SOURCE\""));
            Assert.That(json, Does.Not.Contain("wasSearched"));
            Assert.That(changed.ModifiedAtUtc, Is.GreaterThanOrEqualTo(created.ModifiedAtUtc));
        }
    }

    [Test]
    public async Task APerspectiveAndAStoryStoredOneAfterTheOtherBothRemain()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");

        await store.SaveStoryPerspectiveAsync(created.ProjectId, "Landwirt*innen in der Region");
        await store.AddStoryAsync(created.ProjectId, Scene("Pflegende Angehörige", CREATED_AT_UTC));
        var loaded = await this.CreateStore().LoadStoriesAsync(created.ProjectId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.PerspectiveDraft, Is.EqualTo("Landwirt*innen in der Region"));
            Assert.That(loaded.Stories.Single().Perspective, Is.EqualTo("Pflegende Angehörige"));
        }
    }

    [Test]
    public async Task TheNewestStoryComesFirst()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");

        await store.AddStoryAsync(created.ProjectId, Scene("Erste", CREATED_AT_UTC));
        await store.AddStoryAsync(created.ProjectId, Scene("Zweite", CREATED_AT_UTC.AddMinutes(5)));
        var loaded = await store.LoadStoriesAsync(created.ProjectId);

        Assert.That(loaded.NewestFirst.Select(story => story.Perspective), Is.EqualTo(new[] { "Zweite", "Erste" }));
    }

    [Test]
    public async Task DeletingAStoryKeepsTheOthers()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");
        var first = Scene("Erste", CREATED_AT_UTC);
        var second = Scene("Zweite", CREATED_AT_UTC.AddMinutes(5));
        await store.AddStoryAsync(created.ProjectId, first);
        await store.AddStoryAsync(created.ProjectId, second);

        await store.DeleteStoryAsync(created.ProjectId, first.Id);
        await store.DeleteStoryAsync(created.ProjectId, Guid.NewGuid());
        var loaded = await store.LoadStoriesAsync(created.ProjectId);

        Assert.That(loaded.Stories.Select(story => story.Id), Is.EqualTo(new[] { second.Id }));
    }

    [Test]
    public async Task DamagedStoriesStayAsTheyAre()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");
        var path = await this.WriteStoriesAsync(created.ProjectId, """{ "schemaVersion": 1, "perspectiveDraft": "", "stories": [ null ] }""");

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThrowsAsync<InvalidDataException>(async () => await store.LoadStoriesAsync(created.ProjectId));
            await Assert.ThrowsAsync<InvalidDataException>(async () => await store.AddStoryAsync(created.ProjectId, Scene("Pflegende Angehörige", CREATED_AT_UTC)));
            await Assert.ThrowsAsync<InvalidDataException>(async () => await store.SaveStoryPerspectiveAsync(created.ProjectId, "Pflegende Angehörige"));
            Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo("""{ "schemaVersion": 1, "perspectiveDraft": "", "stories": [ null ] }"""));
        }
    }

    [Test]
    public async Task AStoryOfAnUnknownKindIsRefused()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");
        await this.WriteStoriesAsync(created.ProjectId, """{ "schemaVersion": 1, "perspectiveDraft": "", "stories": [ { "id": "6f2b1c1e-1a54-4f0e-9d4b-2f3a8f4e5d61", "kind": "POEM" } ] }""");

        await Assert.ThrowsAsync<InvalidDataException>(async () => await store.LoadStoriesAsync(created.ProjectId));
    }

    [Test]
    public async Task StoriesOfANewerVersionStayAsTheyAre()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");
        await this.WriteStoriesAsync(created.ProjectId, $$"""{ "schemaVersion": {{BflStoryCollection.CURRENT_SCHEMA_VERSION + 1}}, "perspectiveDraft": "", "stories": [] }""");

        await Assert.ThrowsAsync<InvalidDataException>(async () => await store.LoadStoriesAsync(created.ProjectId));
    }

    [Test]
    public async Task AStoryOfAMissingPreparationIsNotStored()
    {
        var store = this.CreateStore();

        await Assert.ThrowsAsync<FileNotFoundException>(async () => await store.AddStoryAsync(Guid.NewGuid(), Scene("Pflegende Angehörige", CREATED_AT_UTC)));
    }

    [Test]
    public async Task DeletingThePreparationDeletesItsStories()
    {
        var store = this.CreateStore();
        var created = await store.CreateAsync("Panel");
        await store.AddStoryAsync(created.ProjectId, Scene("Pflegende Angehörige", CREATED_AT_UTC));

        await store.DeleteAsync(created.ProjectId);

        Assert.That(File.Exists(this.StoriesPath(created.ProjectId)), Is.False);
    }

    private static BflStory Scene(string perspective, DateTimeOffset createdAtUtc) => new()
    {
        Id = Guid.NewGuid(),
        Kind = BflStoryKind.FICTIONAL_SCENE,
        Perspective = perspective,
        Text = "Eine fiktive Szene.",
        CreatedAtUtc = createdAtUtc,
    };

    private static BflStory Literature() => new()
    {
        Id = Guid.NewGuid(),
        Kind = BflStoryKind.LITERATURE,
        Perspective = "Pflegende Angehörige",
        Text = "Eine Tochter pflegt ihre Mutter und arbeitet nachts.",
        Author = "Anna Beispiel",
        Work = "Nachtschichten",
        Url = "https://example.org/nachtschichten",
        Quote = "Die Nacht gehört mir nicht mehr.",
        SearchOutcome = BflStorySearchOutcome.VERIFIED_SOURCE,
        SearchedEventTopic = "Pflege im Alter",
        SearchQueries = ["Erfahrungsbericht pflegende Angehörige"],
        Pages = [new() { Title = "Nachtschichten", Url = "https://example.org/nachtschichten" }],
        CreatedAtUtc = CREATED_AT_UTC,
    };

    private async Task<string> WriteStoriesAsync(Guid projectId, string content)
    {
        var path = this.StoriesPath(projectId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content);
        return path;
    }

    private string StoriesPath(Guid projectId) => Path.Combine(this.dataDirectory, BeyondFactsLabStore.ROOT_DIRECTORY_NAME, projectId.ToString("D"), "steps", "values", "stories.json");

    private BeyondFactsLabStore CreateStore() => new(NullLogger<BeyondFactsLabStore>.Instance, new BflStorageOptions { DataDirectory = this.dataDirectory });
}