namespace AIStudio.Provider.GWDG;

/// <summary>
/// A data model for the response from the SAIA models endpoint.
/// </summary>
/// <param name="Data">The models SAIA serves.</param>
public readonly record struct GWDGModelsResponse(IList<GWDGModel> Data);