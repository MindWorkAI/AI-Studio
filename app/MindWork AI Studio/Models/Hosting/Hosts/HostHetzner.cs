using AIStudio.Models.Matching;
using AIStudio.Provider;

namespace AIStudio.Models.Hosting.Hosts;

/// <summary>
/// Hetzner's Inference API, which names the open weights it serves as the hub does.
/// </summary>
/// <remarks>
/// Its catalog reads like the hub's: "zai-org/GLM-5.3", "Aleph-Alpha/Kolibri-1", "BAAI/bge-m3". So the
/// organization comes off, and with it comes the vendor -- stated rather than guessed from the name.
///
/// Some models appear a second time under the spelling of other gateways, such as "z-ai/glm-5.3".
/// Both spellings reach the same model, and both unwrap to the same name here; the provider shows
/// only one of them.
/// </remarks>
public sealed class HostHetzner : ModelHost
{
    /// <inheritdoc />
    public override LLMProviders Provider => LLMProviders.HETZNER;

    /// <inheritdoc />
    public override ModelSource Source => new("https://docs.hetzner.com/ai/inference-api/models/models-and-licences", new DateOnly(2026, 12, 7), "Open weights named as the hub names them, some of them also under a second, lowercase name, served through the OpenAI-compatible chat completion API.");

    /// <inheritdoc />
    public override bool TryUnwrap(in ModelId id, out ModelId inner, out ModelVendor? declaredVendor) => HostNaming.TrySplitOrganization(id, out inner, out declaredVendor);
}