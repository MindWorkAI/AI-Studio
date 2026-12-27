using AIStudio.AIOperations.ImageDescription;
using AIStudio.Provider;
using AIStudio.Tools.ImageDescriptions;

using Microsoft.Extensions.Logging.Abstractions;

using Host = AIStudio.Provider.SelfHosted.Host;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Checks how AI Studio keeps the descriptions of images in the data folder, and which request gets which of them.
/// </summary>
[TestFixture]
public sealed class ImageDescriptionStoreTests
{
    private const string CONTENT_HASH = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OTHER_CONTENT_HASH = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static readonly DateTimeOffset NOW = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly AIStudio.Settings.Provider PROVIDER = new()
    {
        Id = "provider-1",
        InstanceName = "Images",
        UsedLLMProvider = LLMProviders.SELF_HOSTED,
        Host = Host.OLLAMA,
        Hostname = "http://localhost:11434",
        Model = new Model("vision-model", null),
    };

    private string dataDirectory = null!;

    [SetUp]
    public void CreateDataDirectory() => this.dataDirectory = Directory.CreateTempSubdirectory("image-descriptions-").FullName;

    [TearDown]
    public void DeleteDataDirectory() => Directory.Delete(this.dataDirectory, true);

    [Test]
    public async Task AStoredDescriptionComesBackAsItWas()
    {
        var key = ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER);
        await this.SaveAsync(key);

        var image = await this.LoadAsync(key);

        Assert.That(image, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(image!.Description, Is.EqualTo("Ein Straßenschild „Łódź“ vor einem Café."));
            Assert.That(image.Objects.Single(), Is.EqualTo(new DescribedObject { Name = "Schild", Count = "1", Details = "grün" }));
            Assert.That(image.Text, Is.EqualTo("Łódź\n東京 서울"));
            Assert.That(File.ReadAllText(this.PathOf(key)), Does.Contain("Straßenschild").And.Contain("東京"), "People who look into the data folder can read the file.");
        }
    }

    [Test]
    public async Task AStoredAnswerComesBackAsItWas()
    {
        var key = ImageDescriptionKey.OfAnswer(CONTENT_HASH, "Was steht auf dem Schild?", PROVIDER);
        await ImageDescriptionStore.SaveAnswerAsync(this.dataDirectory, key, new StoredImageAnswer { Model = "vision-model", Question = "Was steht auf dem Schild?", Answer = "„Łódź“ und 東京." }, NullLogger.Instance, CancellationToken.None);
        File.SetLastWriteTimeUtc(this.PathOf(key), NOW.AddDays(-20).UtcDateTime);

        var answer = await this.LoadAnswerAsync(key);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Is.EqualTo("„Łódź“ und 東京."));
            Assert.That(File.GetLastWriteTimeUtc(this.PathOf(key)), Is.EqualTo(NOW.UtcDateTime).Within(TimeSpan.FromSeconds(2)), "A use lets the answer stay.");
            Assert.That(await File.ReadAllTextAsync(this.PathOf(key)), Does.Contain("Was steht auf dem Schild?"), "People who look into the data folder see which question it answers.");
        }
    }

    [TestCase("{ not JSON")]
    [TestCase("null")]
    [TestCase("""{ "answer": null }""")]
    [TestCase("""{ "answer": " " }""")]
    public async Task ABrokenAnswerIsNotUsed(string content)
    {
        var key = ImageDescriptionKey.OfAnswer(CONTENT_HASH, "Is it red?", PROVIDER);
        await this.SaveAsync(key);
        await File.WriteAllTextAsync(this.PathOf(key), content);

        Assert.That(await this.LoadAnswerAsync(key), Is.Null, "The model gets asked again rather than the request failing.");
    }

    [Test]
    public async Task AUseLetsADescriptionStay()
    {
        var key = ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER);
        await this.SaveAsync(key);
        File.SetLastWriteTimeUtc(this.PathOf(key), NOW.AddDays(-20).UtcDateTime);

        await this.LoadAsync(key);

        Assert.That(File.GetLastWriteTimeUtc(this.PathOf(key)), Is.EqualTo(NOW.UtcDateTime).Within(TimeSpan.FromSeconds(2)));
    }

    [TestCase("{ not JSON")]
    [TestCase("null")]
    [TestCase("""{ "image": null }""")]
    [TestCase("""{ "image": { "description": "A photo.", "objects": null, "text": "" } }""")]
    [TestCase("""{ "image": { "description": "A photo.", "objects": [null], "text": "" } }""")]
    [TestCase("""{ "image": { "description": "A photo.", "objects": [], "text": null } }""")]
    [TestCase("""{ "image": { "description": " ", "objects": [], "text": "" } }""")]
    public async Task ABrokenDescriptionIsNotUsed(string content)
    {
        var key = ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER);
        await this.SaveAsync(key);
        await File.WriteAllTextAsync(this.PathOf(key), content);

        Assert.That(await this.LoadAsync(key), Is.Null, "The image gets described again rather than the request failing.");
    }

    [Test]
    public void TheKeyStandsForEverythingTheAnswerDependsOn()
    {
        var keys = new[]
        {
            ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER),
            ImageDescriptionKey.OfDescription(OTHER_CONTENT_HASH, PROVIDER),
            ImageDescriptionKey.OfAnswer(CONTENT_HASH, "How many people are there?", PROVIDER),
            ImageDescriptionKey.OfAnswer(CONTENT_HASH, "Who wears a helmet?", PROVIDER),
            ImageDescriptionKey.OfAnswer(OTHER_CONTENT_HASH, "Who wears a helmet?", PROVIDER),
            ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER with { UsedLLMProvider = LLMProviders.OPEN_AI }),
            ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER with { Host = Host.LM_STUDIO }),
            ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER with { Hostname = "http://gpu.example.com:11434" }),
            ImageDescriptionKey.OfDescription(CONTENT_HASH, PROVIDER with { Model = new Model("another-model", null) }),
        };

        Assert.That(keys, Is.Unique);
    }

    [Test]
    public void TheKeyIgnoresWhatDoesNotChangeTheAnswer()
    {
        var key = ImageDescriptionKey.OfAnswer(CONTENT_HASH, "How many people are there?", PROVIDER);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageDescriptionKey.OfAnswer(CONTENT_HASH, " How many people are there?\n", PROVIDER), Is.EqualTo(key));
            Assert.That(ImageDescriptionKey.OfAnswer(CONTENT_HASH, "How many people are there?", PROVIDER with { Id = "provider-2", InstanceName = "Renamed" }), Is.EqualTo(key), "The same model at the same place answers alike, whatever the user calls it.");
        }
    }

    [TestCase("../settings")]
    [TestCase("")]
    [TestCase("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    public void AnythingElseThanAKeyNamesNoFile(string key) =>
        Assert.That(async () => await this.LoadAsync(key), Throws.ArgumentException);

    private Task<DescribedImage?> LoadAsync(string key) => ImageDescriptionStore.TryLoadDescriptionAsync(this.dataDirectory, key, NOW, NullLogger.Instance, CancellationToken.None);

    private Task<string?> LoadAnswerAsync(string key) => ImageDescriptionStore.TryLoadAnswerAsync(this.dataDirectory, key, NOW, NullLogger.Instance, CancellationToken.None);

    private Task SaveAsync(string key) => ImageDescriptionStore.SaveDescriptionAsync(this.dataDirectory, key, new StoredImageDescription
    {
        Model = "vision-model",
        Image = new DescribedImage
        {
            Description = "Ein Straßenschild „Łódź“ vor einem Café.",
            Objects = [new DescribedObject { Name = "Schild", Count = "1", Details = "grün" }],
            Text = "Łódź\n東京 서울",
        },
    }, NullLogger.Instance, CancellationToken.None);

    private string PathOf(string key) => Path.Combine(this.dataDirectory, ImageDescriptionStore.DIRECTORY, $"{key}.json");
}