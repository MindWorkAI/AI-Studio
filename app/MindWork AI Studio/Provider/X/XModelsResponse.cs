namespace AIStudio.Provider.X;

/// <summary>
/// A data model for the response from the xAI models endpoint.
/// </summary>
/// <param name="Data">The models xAI serves.</param>
public readonly record struct XModelsResponse(IList<XModel> Data);