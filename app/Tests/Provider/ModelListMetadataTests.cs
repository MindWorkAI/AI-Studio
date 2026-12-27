using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.DeepSeek;
using AIStudio.Provider.Groq;
using AIStudio.Provider.GWDG;
using AIStudio.Provider.Helmholtz;
using AIStudio.Provider.LiteLLM;
using AIStudio.Provider.OpenRouter;
using AIStudio.Provider.Requesty;
using AIStudio.Provider.X;

using MistralModelsResponse = AIStudio.Provider.Mistral.ModelsResponse;
using SelfHostedModelsResponse = AIStudio.Provider.SelfHosted.ModelsResponse;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks that the numbers a provider already sends actually arrive in the records reading them.
/// </summary>
/// <remarks>
/// Every one of these providers spells the context window differently, and each record renames it
/// to the one word the app uses. Getting such a name wrong fails silently -- the field stays null,
/// the model list still loads, and the only symptom is a window nobody ever sees. The snippets
/// below are shortened answers of the real routes, so that a rename is caught here rather than by
/// somebody wondering why their window never shows up.
///
/// The answers are read with the options of the providers themselves: names in snake case, which is
/// what makes the renaming attributes necessary in the first place.
/// </remarks>
[TestFixture]
public sealed class ModelListMetadataTests
{
    [Test]
    // ReSharper disable once InconsistentNaming
    public void VLLMStatesTheWindowItWasStartedWith()
    {
        var response = JsonSerializer.Deserialize<SelfHostedModelsResponse>("""
                                                                           {
                                                                               "object": "list",
                                                                               "data": [
                                                                                   { "id": "Qwen/Qwen3-32B", "object": "model", "owned_by": "vllm", "max_model_len": 32768 }
                                                                               ]
                                                                           }
                                                                           """, ProviderJsonOptions.OPTIONS);

        Assert.That(response.Data, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data![0].ContextWindowTokens, Is.EqualTo(32_768));
            Assert.That(response.Data[0].OwnedBy, Is.EqualTo("vllm"), "Read with the shared options, this one arrives too -- it did not before.");
        }
    }

    [Test]
    public void LiteLLMBehindTheSelfHostedProviderStatesTheWindowAsTheMaximumInput()
    {
        var response = JsonSerializer.Deserialize<SelfHostedModelsResponse>("""
                                                                           {
                                                                               "object": "list",
                                                                               "data": [
                                                                                   { "id": "Qwen/Qwen3.8-27B-FP8", "object": "model", "owned_by": "openai", "mode": "chat", "max_input_tokens": 262144, "max_output_tokens": 262144 },
                                                                                   { "id": "Qwen/Qwen3-32B", "object": "model", "owned_by": "vllm", "max_model_len": 32768, "max_input_tokens": 40960 }
                                                                               ]
                                                                           }
                                                                           """, ProviderJsonOptions.OPTIONS);

        Assert.That(response.Data, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data![0].ContextWindowTokens, Is.EqualTo(262_144));
            Assert.That(response.Data[1].ContextWindowTokens, Is.EqualTo(32_768), "The window vLLM was started with comes first.");
        }
    }

    [Test]
    public void AnEngineWhichStatesNoWindowLeavesItUnknown()
    {
        //
        // Ollama and LM Studio answer the very same route without that field. Nothing may fail
        // over it, and nothing may be invented for it either.
        //
        var response = JsonSerializer.Deserialize<SelfHostedModelsResponse>("""
                                                                           {
                                                                               "object": "list",
                                                                               "data": [ { "id": "gemma3:1b", "object": "model" } ]
                                                                           }
                                                                           """, ProviderJsonOptions.OPTIONS);

        Assert.That(response.Data, Is.Not.Null);
        Assert.That(response.Data![0].ContextWindowTokens, Is.Null);
    }

    [Test]
    public void OpenRouterStatesTheWindowOfTheModel()
    {
        var response = JsonSerializer.Deserialize<OpenRouterModelsResponse>("""
                                                                           {
                                                                               "data": [
                                                                                   {
                                                                                       "id": "anthropic/claude-sonnet-4.5",
                                                                                       "name": "Anthropic: Claude Sonnet 4.5",
                                                                                       "context_length": 1000000,
                                                                                       "architecture": { "tokenizer": "Claude" },
                                                                                       "top_provider": { "max_completion_tokens": 64000 }
                                                                                   }
                                                                               ]
                                                                           }
                                                                           """, ProviderJsonOptions.OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(1_000_000));
            Assert.That(response.Data[0].Name, Is.EqualTo("Anthropic: Claude Sonnet 4.5"), "The fields we do read keep working next to the fields we deliberately do not.");
        }
    }

    [Test]
    public void GroqStatesTheWindowAsTheContextWindow()
    {
        var response = JsonSerializer.Deserialize<GroqModelsResponse>("""
                                                                     {
                                                                         "object": "list",
                                                                         "data": [ { "id": "llama-3.3-70b-versatile", "object": "model", "context_window": 131072 } ]
                                                                     }
                                                                     """, ProviderJsonOptions.OPTIONS);

        Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(131_072));
    }

    [Test]
    public void LiteLLMStatesTheWindowAsTheMaximumInput()
    {
        var response = JsonSerializer.Deserialize<LiteLLMModelsResponse>("""
                                                                        {
                                                                            "object": "list",
                                                                            "data": [
                                                                                { "id": "Qwen/Qwen3.8-27B-FP8", "object": "model", "created": 1677610602, "owned_by": "openai", "mode": "chat", "max_input_tokens": 262144, "max_output_tokens": 262144 },
                                                                                { "id": "openai/gpt-oss-120b", "object": "model", "created": 1677610602, "owned_by": "openai" }
                                                                            ]
                                                                        }
                                                                        """, ProviderJsonOptions.OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(262_144));
            Assert.That(response.Data[1].ContextWindowTokens, Is.Null, "An older proxy states no window, which has to stay unknown.");
        }
    }

    [Test]
    public void AnthropicStatesTheWindowAsTheMaximumInput()
    {
        var response = JsonSerializer.Deserialize<AnthropicModelsResponse>("""
                                                                          {
                                                                              "data": [
                                                                                  {
                                                                                      "id": "claude-opus-5-5",
                                                                                      "type": "model",
                                                                                      "display_name": "Claude Opus 5.5",
                                                                                      "created_at": "2026-09-01T00:00:00Z",
                                                                                      "max_input_tokens": 1000000,
                                                                                      "max_tokens": 128000,
                                                                                      "capabilities": { "image_input": { "supported": true } }
                                                                                  },
                                                                                  { "id": "claude-3-haiku-20240307", "type": "model", "display_name": "Claude Haiku 3", "created_at": "2024-03-07T00:00:00Z" }
                                                                              ],
                                                                              "has_more": false,
                                                                              "first_id": "claude-opus-5-5",
                                                                              "last_id": "claude-3-haiku-20240307"
                                                                          }
                                                                          """, ProviderJsonOptions.OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(1_000_000));
            Assert.That(response.Data[0].DisplayName, Is.EqualTo("Claude Opus 5.5"), "The display name keeps arriving next to the window.");
            Assert.That(response.Data[1].ContextWindowTokens, Is.Null, "An answer without the window leaves it unknown.");
        }
    }

    [Test]
    public void XStatesTheWindowAsTheContextLength()
    {
        var response = JsonSerializer.Deserialize<XModelsResponse>("""
                                                                  {
                                                                      "object": "list",
                                                                      "data": [
                                                                          { "id": "grok-4", "object": "model", "created": 1752019200, "owned_by": "xai", "context_length": 256000, "aliases": [ "grok-4-latest" ] },
                                                                          { "id": "grok-imagine-image", "object": "model", "created": 1752019200, "owned_by": "xai", "context_length": null }
                                                                      ]
                                                                  }
                                                                  """, ProviderJsonOptions.OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(256_000));
            Assert.That(response.Data[1].ContextWindowTokens, Is.Null);
        }
    }

    [Test]
    public void DeepSeekStatesTheWindowAndANameToShow()
    {
        var response = JsonSerializer.Deserialize<DeepSeekModelsResponse>("""
                                                                         {
                                                                             "object": "list",
                                                                             "data": [
                                                                                 { "id": "deepseek-v4-pro", "object": "model", "owned_by": "deepseek", "name": "DeepSeek V4 Pro", "context_window": 1048576, "max_output_tokens": 393216 },
                                                                                 { "id": "deepseek-chat", "object": "model", "owned_by": "deepseek" }
                                                                             ]
                                                                         }
                                                                         """, ProviderJsonOptions.OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(1_048_576));
            Assert.That(response.Data[0].Name, Is.EqualTo("DeepSeek V4 Pro"));
            Assert.That(response.Data[1].ContextWindowTokens, Is.Null);
            Assert.That(response.Data[1].Name, Is.Null);
        }
    }

    [Test]
    public void GWDGStatesANameToShowButNoWindow()
    {
        var response = JsonSerializer.Deserialize<GWDGModelsResponse>("""
                                                                     {
                                                                         "object": "list",
                                                                         "data": [
                                                                             { "id": "qwen3.8-27b", "object": "model", "owned_by": "chat-ai", "created": 1787844341, "name": "Qwen 3.8 27B", "status": "ready", "demand": 0, "input": ["text", "image", "video"], "output": ["text", "thought"] },
                                                                             { "id": "meta-llama-3.1-8b-instruct", "object": "model", "owned_by": "chat-ai", "created": 1772676421, "status": "ready", "demand": 0, "input": ["text"], "output": ["text"] }
                                                                         ]
                                                                     }
                                                                     """, ProviderJsonOptions.OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data[0].Id, Is.EqualTo("qwen3.8-27b"));
            Assert.That(response.Data[0].Name, Is.EqualTo("Qwen 3.8 27B"));
            Assert.That(response.Data[1].Name, Is.Null);
        }
    }

    [Test]
    public void BlabladorStatesTheWindowItWasStartedWith()
    {
        var response = JsonSerializer.Deserialize<HelmholtzModelsResponse>("""
                                                                          {
                                                                              "object": "list",
                                                                              "data": [
                                                                                  { "id": "alias-large", "object": "model", "created": 1765000000, "owned_by": "vllm", "max_model_len": 131072, "permission": [] },
                                                                                  { "id": "alias-embeddings", "object": "model", "created": 1765000000, "owned_by": "vllm" }
                                                                              ]
                                                                          }
                                                                          """, ProviderJsonOptions.OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(131_072));
            Assert.That(response.Data[1].ContextWindowTokens, Is.Null);
        }
    }

    [Test]
    public void RequestyStatesTheWindowAsTheContextWindow()
    {
        var response = JsonSerializer.Deserialize<RequestyModelsResponse>("""
                                                                         {
                                                                             "object": "list",
                                                                             "data": [ { "id": "openai/gpt-4o-mini", "object": "model", "api": "chat", "context_window": 128000, "max_output_tokens": 16384 } ]
                                                                         }
                                                                         """, ProviderJsonOptions.OPTIONS);

        Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(128_000));
    }

    [Test]
    public void MistralStatesTheWindowAsAMaximumLength()
    {
        var response = JsonSerializer.Deserialize<MistralModelsResponse>("""
                                                                        {
                                                                            "object": "list",
                                                                            "data": [ { "id": "mistral-large-latest", "object": "model", "created": 1700000000, "owned_by": "mistralai", "max_context_length": 131072 } ]
                                                                        }
                                                                        """, ProviderJsonOptions.OPTIONS);

        Assert.That(response.Data[0].ContextWindowTokens, Is.EqualTo(131_072));
    }

    [Test]
    public void TheRouterStatesAWindowPerInferenceProvider()
    {
        var response = JsonSerializer.Deserialize<AIStudio.Provider.HuggingFace.ModelsResponse>("""
                                                                                               {
                                                                                                   "data": [
                                                                                                       {
                                                                                                           "id": "deepseek-ai/DeepSeek-R1",
                                                                                                           "providers": [
                                                                                                               { "provider": "novita", "status": "live", "context_length": 64000 },
                                                                                                               { "provider": "together", "status": "live", "context_length": 128000 }
                                                                                                           ]
                                                                                                       }
                                                                                                   ]
                                                                                               }
                                                                                               """, ProviderJsonOptions.OPTIONS);

        Assert.That(response.Data[0].Providers, Is.Not.Null);
        Assert.That(response.Data[0].Providers![0].ContextWindowTokens, Is.EqualTo(64_000));
    }
}