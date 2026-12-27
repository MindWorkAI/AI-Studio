namespace AIStudio.Provider.Anthropic;

/// <summary>
/// A data model for the response from the Anthropic models endpoint.
/// </summary>
/// <param name="Data">The models Anthropic serves.</param>
public readonly record struct AnthropicModelsResponse(IList<AnthropicModel> Data);