using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.Hetzner;

namespace AIStudio.Tests.Provider.Hetzner;

/// <summary>
/// Checks that every model Hetzner serves is offered once, under the name Hetzner documents for it.
/// </summary>
/// <remarks>
/// Hetzner's list names some models twice: as the hub names them, and a second time as other
/// gateways do. Both names reach the same model, so showing both would only make people wonder
/// which one to pick. The answer below follows Hetzner's documentation of the route, which needs a
/// token to be asked; its names and windows are the ones the documentation states.
/// </remarks>
[TestFixture]
public sealed class HetznerModelListTests
{
    /// <summary>
    /// What "GET /v1/models" answers at Hetzner, shortened to the fields AI Studio reads.
    /// </summary>
    private const string WHAT_HETZNER_ANSWERS =
        """
        {
            "object": "list",
            "data": [
                { "id": "zai-org/GLM-5.3", "max_model_len": 1048576 },
                { "id": "z-ai/glm-5.3", "max_model_len": 1048576 },
                { "id": "zai-org/GLM-5.3-Flash", "max_model_len": 1048576 },
                { "id": "z-ai/glm-5.3-flash", "max_model_len": 1048576 },
                { "id": "Aleph-Alpha/Kolibri-1", "max_model_len": 262144 },
                { "id": "BAAI/bge-m3", "max_model_len": 8192 },
                { "id": "baai/bge-m3", "max_model_len": 8192 }
            ]
        }
        """;

    /// <summary>
    /// The models of that answer as AI Studio offers them: each one once, under the name Hetzner
    /// documents for it, in the order Hetzner listed them.
    /// </summary>
    private static readonly string[] EVERY_MODEL_ONCE = ["zai-org/GLM-5.3", "zai-org/GLM-5.3-Flash", "Aleph-Alpha/Kolibri-1", "BAAI/bge-m3"];

    private static IList<HetznerModel> TheModelsHetznerListed()
    {
        var response = JsonSerializer.Deserialize<HetznerModelsResponse>(WHAT_HETZNER_ANSWERS, ProviderJsonOptions.OPTIONS);
        Assert.That(response.Data, Is.Not.Null, "The answer has to be readable before anything can be left out of it.");
        return response.Data;
    }

    [Test]
    public void EveryModelIsOfferedOnceUnderItsHubName()
    {
        var offered = TheModelsHetznerListed();

        Assert.That(ProviderHetzner.WithoutSecondNames(offered).Select(model => model.Id), Is.EqualTo(EVERY_MODEL_ONCE));
    }

    [Test]
    public void TheHubNameStaysWhenTheSecondNameComesFirst()
    {
        //
        // Nothing promises the order of the list. Keeping whichever name came first would offer
        // the second name as soon as Hetzner sorted its list differently.
        //
        var offered = TheModelsHetznerListed().Reverse();

        Assert.That(ProviderHetzner.WithoutSecondNames(offered).Select(model => model.Id), Is.EquivalentTo(EVERY_MODEL_ONCE));
    }

    [Test]
    public void TheSameNameOfTwoPublishersIsTwoModels()
    {
        //
        // Where we know no vendor for the organizations, the organizations themselves have to
        // match. A model name alone says nothing about who built it.
        //
        HetznerModel[] offered =
        [
            new("acme/Model-1", null),
            new("other/model-1", null)
        ];

        Assert.That(ProviderHetzner.WithoutSecondNames(offered).Select(model => model.Id), Is.EqualTo(offered.Select(model => model.Id)));
    }

    [Test]
    public void TheWindowArrivesForEveryName()
    {
        var offered = TheModelsHetznerListed();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offered.Single(model => model.Id == "Aleph-Alpha/Kolibri-1").ContextWindowTokens, Is.EqualTo(262_144));
            Assert.That(offered.Single(model => model.Id == "z-ai/glm-5.3").ContextWindowTokens, Is.EqualTo(1_048_576), "An instance configured with the second name still needs to know its window.");
            Assert.That(offered.Single(model => model.Id == "BAAI/bge-m3").ContextWindowTokens, Is.EqualTo(8_192));
        }
    }
}