using static AIStudio.Provider.Capability;

namespace AIStudio.Models.AlephAlpha;

/// <summary>
/// Kolibri, from Aleph Alpha.
/// </summary>
/// <remarks>
/// The line reads and writes text, calls tools, and thinks unless the request says "none". Its card
/// states no default, but Hetzner, which serves it, does: "high". Hetzner also serves it with a
/// window of 262,144 tokens, a quarter of what the card allows. The window is therefore left to the
/// model list of the provider, which states it for every model.
/// </remarks>
public sealed class KolibriFamily : ModelFamily
{
    /// <inheritdoc />
    public override ModelVendor Vendor => ModelVendor.ALEPH_ALPHA;

    /// <inheritdoc />
    public override ModelSource Source => new("https://huggingface.co/Aleph-Alpha/Kolibri-1", new DateOnly(2026, 12, 7), "Text only, tool calling, and a reasoning mode which is switched off with \"none\"; the default comes from https://docs.hetzner.com/ai/inference-api/models/models-and-licences.");

    /// <inheritdoc />
    protected override void Declare(ModelFamilyBuilder builder)
    {
        builder.Rule("kolibri").AsSegment()
            .Capabilities(TEXT_INPUT | TEXT_OUTPUT | FUNCTION_CALLING)
            .Apis(CHAT_COMPLETION_API)
            .Reasoning(ReasoningSupport.ON_BY_DEFAULT);
    }
}