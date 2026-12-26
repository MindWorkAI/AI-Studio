namespace AIStudio.Provider;

/// <summary>
/// Answers questions about the list of models which a provider reported.
/// </summary>
public static class ModelExtensions
{
    /// <param name="models">The models which the provider reported.</param>
    extension(IEnumerable<Model> models)
    {
        /// <summary>
        /// Checks whether the provider still offers a model.
        /// </summary>
        /// <remarks>
        /// This is less strict than comparing two models: somebody may have typed the ID, e.g., into a configuration
        /// plugin, so white space around it and its casing do not matter. The check before a request and the hint in
        /// the provider settings both ask here, so that they never disagree about a model.
        /// </remarks>
        /// <param name="model">The model to look for.</param>
        /// <returns>True, when the list contains the model. A model without an ID is never part of it.</returns>
        public bool ContainsModel(Model model)
        {
            if (string.IsNullOrWhiteSpace(model.Id))
                return false;

            var modelId = model.Id.Trim();
            return models.Any(candidate => string.Equals(candidate.Id?.Trim(), modelId, StringComparison.OrdinalIgnoreCase));
        }
    }
}