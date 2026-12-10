namespace AIStudio.Provider.LiteLLM;

/// <summary>
/// A data model for the response from the LiteLLM models endpoint.
/// </summary>
/// <param name="Data">The models the proxy serves.</param>
public readonly record struct LiteLLMModelsResponse(IList<LiteLLMModel> Data);