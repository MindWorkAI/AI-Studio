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
        var key = ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER);
        await this.SaveAsync(key);

        var image = await this.LoadAsync(key);

        Assert.That(image, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(image!.Description, Is.EqualTo("Ein Straßenschild „Łódź“ vor einem Café."));
            Assert.That(image.Objects.Single(), Is.EqualTo(new DescribedObject { Name = "Schild", Count = "1", Details = "grün" }));
            Assert.That(image.Text, Is.EqualTo("Łódź\n東京 서울"));
            Assert.That(image.Answer, Is.Empty);
            Assert.That(File.ReadAllText(this.PathOf(key)), Does.Contain("Straßenschild").And.Contain("東京"), "People who look into the data folder can read the file.");
        }
    }

    [Test]
    public async Task AUseLetsADescriptionStay()
    {
        var key = ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER);
        await this.SaveAsync(key);
        File.SetLastWriteTimeUtc(this.PathOf(key), NOW.AddDays(-20).UtcDateTime);

        await this.LoadAsync(key);

        Assert.That(File.GetLastWriteTimeUtc(this.PathOf(key)), Is.EqualTo(NOW.UtcDateTime).Within(TimeSpan.FromSeconds(2)));
    }

    [TestCase("{ not JSON")]
    [TestCase("null")]
    [TestCase("""{ "image": null }""")]
    [TestCase("""{ "image": { "description": "A photo.", "objects": null, "text": "", "answer": "" } }""")]
    [TestCase("""{ "image": { "description": "A photo.", "objects": [null], "text": "", "answer": "" } }""")]
    [TestCase("""{ "image": { "description": "A photo.", "objects": [], "text": null, "answer": "" } }""")]
    [TestCase("""{ "image": { "description": " ", "objects": [], "text": "", "answer": "" } }""")]
    public async Task ABrokenDescriptionIsNotUsed(string content)
    {
        var key = ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER);
        await this.SaveAsync(key);
        await File.WriteAllTextAsync(this.PathOf(key), content);

        Assert.That(await this.LoadAsync(key), Is.Null, "The image gets described again rather than the request failing.");
    }

    [Test]
    public void TheKeyStandsForEverythingTheAnswerDependsOn()
    {
        var keys = new[]
        {
            ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER),
            ImageDescriptionKey.Of(OTHER_CONTENT_HASH, string.Empty, PROVIDER),
            ImageDescriptionKey.Of(CONTENT_HASH, "How many people are there?", PROVIDER),
            ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER with { UsedLLMProvider = LLMProviders.OPEN_AI }),
            ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER with { Host = Host.LM_STUDIO }),
            ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER with { Hostname = "http://gpu.example.com:11434" }),
            ImageDescriptionKey.Of(CONTENT_HASH, string.Empty, PROVIDER with { Model = new Model("another-model", null) }),
        };

        Assert.That(keys, Is.Unique);
    }

    [Test]
    public void TheKeyIgnoresWhatDoesNotChangeTheAnswer()
    {
        var key = ImageDescriptionKey.Of(CONTENT_HASH, "How many people are there?", PROVIDER);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageDescriptionKey.Of(CONTENT_HASH, " How many people are there?\n", PROVIDER), Is.EqualTo(key));
            Assert.That(ImageDescriptionKey.Of(CONTENT_HASH, "How many people are there?", PROVIDER with { Id = "provider-2", InstanceName = "Renamed" }), Is.EqualTo(key), "The same model at the same place answers alike, whatever the user calls it.");
        }
    }

    [TestCase("../settings")]
    [TestCase("")]
    [TestCase("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    public void AnythingElseThanAKeyNamesNoFile(string key) =>
        Assert.That(async () => await this.LoadAsync(key), Throws.ArgumentException);

    private Task<DescribedImage?> LoadAsync(string key) => ImageDescriptionStore.TryLoadAsync(this.dataDirectory, key, NOW, NullLogger.Instance, CancellationToken.None);

    private Task SaveAsync(string key) => ImageDescriptionStore.SaveAsync(this.dataDirectory, key, new StoredImageDescription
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