using AIStudio.Chat;
using AIStudio.Provider;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks whom an answer names as its author, and that a copy of the answer keeps it, see AnswerAuthor.
/// </summary>
[TestFixture]
public sealed class AnswerAuthorTests
{
    [TestCase("Qwen/Qwen3.8-Flash-Next-FP8", "Qwen/Qwen3.8-Flash-Next-FP8", "Qwen 3.8 Flash Next 180B", "Qwen 3.8 Flash Next 180B", Description = "The name the provider selection shows, not the name on the backend.")]
    [TestCase("gpt-5.1-2025-11-13", "GPT-5.1", "", "GPT-5.1", Description = "Without a name of the provider, the display name of the model.")]
    [TestCase("gpt-5.1-2025-11-13", "", "", "gpt-5.1-2025-11-13", Description = "Without any name, the ID of the model.")]
    public void TheModelIsTheAuthor(string modelId, string modelDisplayName, string providerInstanceName, string expected)
    {
        var author = new AnswerAuthor { ProviderInstanceName = providerInstanceName, ModelId = modelId, ModelDisplayName = modelDisplayName };
        Assert.That(author.ToAuthorName(), Is.EqualTo(expected));
    }

    [Test]
    public void AModelWhichTheHostChoosesNamesTheProvider()
    {
        var author = new AnswerAuthor { ProviderInstanceName = "Local llama.cpp", ModelId = Model.SYSTEM_MODEL.Id };
        Assert.That(author.ToAuthorName(), Is.EqualTo("Local llama.cpp"), "The ID of such a model means nothing to the user.");
    }

    [Test]
    public void ACopiedAnswerKeepsItsAuthorAndItsEnd()
    {
        var completedAt = new DateTimeOffset(2026, 11, 30, 14, 32, 0, TimeSpan.Zero);
        var answer = new ContentText
        {
            Text = "The board met on Monday.",
            Author = new AnswerAuthor { ProviderId = "provider", ProviderInstanceName = "OpenAI (team key)", ProviderType = LLMProviders.OPEN_AI, ModelId = "gpt-5.1" },
            CompletedAt = completedAt,
        };

        var copy = (ContentText)answer.DeepClone();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(copy.Author, Is.EqualTo(answer.Author));
            Assert.That(copy.Author, Is.Not.SameAs(answer.Author), "A change of the copy must not reach the answer it came from.");
            Assert.That(copy.CompletedAt, Is.EqualTo(completedAt));
        }
    }
}