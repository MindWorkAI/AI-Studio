namespace AIStudio.Provider.Hetzner;

/// <summary>
/// A data model for the response from the Hetzner models endpoint.
/// </summary>
/// <param name="Data">The models Hetzner serves.</param>
public readonly record struct HetznerModelsResponse(IList<HetznerModel> Data);