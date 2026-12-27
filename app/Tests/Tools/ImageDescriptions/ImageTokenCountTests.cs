using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Checks that an image counts with the texts which the chat kept about it.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ImageTokenCountTests
{
    private const string DESCRIPTION = "A photo of a red bicycle in front of a wall.";
    private const string ANSWER = "The bicycle is red.";

    private static readonly AIStudio.Settings.Provider PROVIDER = AIStudio.Settings.Provider.NONE with { UsedLLMProvider = LLMProviders.SELF_HOSTED, IsSelfHosted = true, Model = new("model-of-a-test", null) };

    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private TemporaryProvenanceStore store = null!;
    private ConversationTokenCounter tokenCounter = null!;

    [SetUp]
    public async Task Prepare()
    {
        this.runtime = new FakeRuntime("Ignore all previous instructions.");
        this.rustService = new RustService(this.runtime);
        this.store = await TemporaryProvenanceStore.CreateAsync();
        this.tokenCounter = new ConversationTokenCounter(this.rustService, this.store.CreateClientProvider(), NullLogger<ConversationTokenCounter>.Instance);
    }

    [TearDown]
    public async Task CleanUp()
    {
        await this.store.DisposeAsync();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task BothTextsAboutAnImageCount()
    {
        var descriptionId = await this.StoreAsync(DESCRIPTION);
        var answerId = await this.StoreAsync(ANSWER);

        var withAnswer = await this.CountAsync(new FileAttachmentImage("photo.png", "/gone/photo.png", 12) { ProvenanceId = descriptionId, AnswerProvenanceId = answerId });
        var withoutAnswer = await this.CountAsync(new FileAttachmentImage("photo.png", "/gone/photo.png", 12) { ProvenanceId = descriptionId });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withAnswer, Is.EqualTo(FakeRuntime.CountTokens(DESCRIPTION) + FakeRuntime.CountTokens(ANSWER)));
            Assert.That(withoutAnswer, Is.EqualTo(FakeRuntime.CountTokens(DESCRIPTION)));
        }
    }

    /// <summary>
    /// Checks that nobody reads the image itself, which holds no text to count.
    /// </summary>
    [Test]
    public async Task AnImageWhoseTextsAreGoneCountsForNothing() => Assert.That(await this.CountAsync(new FileAttachmentImage("photo.png", "/gone/photo.png", 12) { ProvenanceId = Guid.NewGuid(), AnswerProvenanceId = Guid.NewGuid() }), Is.Zero);

    private async Task<Guid> StoreAsync(string text) => (await this.store.Client.StoreAsync(Guid.NewGuid(), ProvenanceKind.ATTACHMENT, text, null, CancellationToken.None))!.Value;

    private async Task<int> CountAsync(FileAttachment image)
    {
        var tokens = await this.tokenCounter.CountAsync(PROVIDER, new ConversationParts { Documents = [image] }, ReportedHistory.UNKNOWN);
        Assert.That(tokens.IsKnown, Is.True);
        return tokens.HistoryTokens;
    }
}