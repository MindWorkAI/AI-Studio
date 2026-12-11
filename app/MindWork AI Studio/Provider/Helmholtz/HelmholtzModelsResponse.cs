namespace AIStudio.Provider.Helmholtz;

/// <summary>
/// A data model for the response from the Blablador models endpoint.
/// </summary>
/// <param name="Data">The models Blablador serves.</param>
public readonly record struct HelmholtzModelsResponse(IList<HelmholtzModel> Data);