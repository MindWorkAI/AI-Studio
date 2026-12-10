namespace AIStudio.Provider.DeepSeek;

/// <summary>
/// A data model for the response from the DeepSeek models endpoint.
/// </summary>
/// <param name="Data">The models DeepSeek serves.</param>
public readonly record struct DeepSeekModelsResponse(IList<DeepSeekModel> Data);