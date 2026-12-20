using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.LiteLLM;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks how the models of a LiteLLM proxy are sorted into the lists they are offered in.
/// </summary>
/// <remarks>
/// A proxy of a recent version states the mode of every model it serves. Where it does, that decides
/// the list, since an organization names its own deployments as it likes. Where it does not, the
/// rules read the name, as they do for every other provider.
/// </remarks>
[TestFixture]
public sealed class LiteLLMModelListTests
{
    /// <summary>
    /// What "GET /v1/models" answers on a LiteLLM proxy, shortened. Added to it: a transcription
    /// model, two entries which state no mode or one we do not know, and a deployment whose name
    /// says nothing about what it is for.
    /// </summary>
    private const string WHAT_A_PROXY_ANSWERS =
        """
        {
            "object": "list",
            "data": [
                { "id": "test/Qwen/Qwen3-VL-Embedding-2B", "object": "model", "created": 1677610602, "owned_by": "openai", "mode": "embedding", "max_input_tokens": 32768, "max_output_tokens": 32768 },
                { "id": "Qwen/Qwen3.8-27B-FP8", "object": "model", "created": 1677610602, "owned_by": "openai", "mode": "chat", "max_input_tokens": 262144, "max_output_tokens": 262144 },
                { "id": "test/Qwen/Qwen3-Embedding-0.6B-Einstein", "object": "model", "created": 1677610602, "owned_by": "openai", "mode": "embedding", "max_input_tokens": 32768, "max_output_tokens": 32768 },
                { "id": "whisper-large-v3", "object": "model", "created": 1677610602, "owned_by": "openai", "mode": "audio_transcription" },
                { "id": "text-embedding-3-small", "object": "model", "created": 1677610602, "owned_by": "openai" },
                { "id": "text-embedding-3-large", "object": "model", "created": 1677610602, "owned_by": "openai", "mode": "a_mode_from_the_future" },
                { "id": "einstein/retrieval-small", "object": "model", "created": 1677610602, "owned_by": "openai", "mode": "embedding" }
            ]
        }
        """;

    [Test]
    public void TheStatedModeDecidesTheKind()
    {
        var models = Read();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ProviderLiteLLM.KindOf(models[0]), Is.EqualTo(ModelKind.EMBEDDING));
            Assert.That(ProviderLiteLLM.KindOf(models[1]), Is.EqualTo(ModelKind.CHAT));
            Assert.That(ProviderLiteLLM.KindOf(models[2]), Is.EqualTo(ModelKind.EMBEDDING));
            Assert.That(ProviderLiteLLM.KindOf(models[3]), Is.EqualTo(ModelKind.TRANSCRIPTION));
            Assert.That(ProviderLiteLLM.KindOf(models[6]), Is.EqualTo(ModelKind.EMBEDDING), "A name the rules would take for a chat model must not decide where the proxy states the mode.");
        }
    }

    [Test]
    public void TheRulesDecideWhereTheProxyStatesNoModeWeKnow()
    {
        var models = Read();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(models[4].StatedKind, Is.Null);
            Assert.That(models[5].StatedKind, Is.Null);
            Assert.That(ProviderLiteLLM.KindOf(models[4]), Is.EqualTo(ModelKind.EMBEDDING));
            Assert.That(ProviderLiteLLM.KindOf(models[5]), Is.EqualTo(ModelKind.EMBEDDING));
        }
    }

    [TestCase("chat", ModelKind.CHAT)]
    [TestCase("responses", ModelKind.CHAT)]
    [TestCase("Chat", ModelKind.CHAT)]
    [TestCase("completion", ModelKind.TEXT_COMPLETION)]
    [TestCase("embedding", ModelKind.EMBEDDING)]
    [TestCase("rerank", ModelKind.RERANKING)]
    [TestCase("image_generation", ModelKind.IMAGE_GENERATION)]
    [TestCase("audio_transcription", ModelKind.TRANSCRIPTION)]
    [TestCase("audio_speech", ModelKind.SPEECH_SYNTHESIS)]
    [TestCase("moderation", ModelKind.MODERATION)]
    public void EveryKnownModeNamesItsKind(string mode, ModelKind expected)
    {
        Assert.That(new LiteLLMModel("any-model", null, mode).StatedKind, Is.EqualTo(expected));
    }

    private static IList<LiteLLMModel> Read() => JsonSerializer.Deserialize<LiteLLMModelsResponse>(WHAT_A_PROXY_ANSWERS, ProviderJsonOptions.OPTIONS).Data;
}