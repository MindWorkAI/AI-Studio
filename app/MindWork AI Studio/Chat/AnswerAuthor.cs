using AIStudio.Provider;

namespace AIStudio.Chat;

/// <summary>
/// Who wrote an answer: the provider as it was configured when the answer was written, and its model.
/// </summary>
/// <remarks>
/// A snapshot, since a provider may be renamed, get another model, or be deleted later, while its
/// answers still name who wrote them. The ID finds the provider again, for its own icon, as long as it
/// exists. Answers written before AI Studio stored this have none, see ContentText.Author.
/// </remarks>
public sealed record AnswerAuthor
{
    /// <summary>
    /// The ID of the provider as configured in the settings.
    /// </summary>
    public string ProviderId { get; set; } = string.Empty;

    /// <summary>
    /// The name the provider had in the settings, for example "OpenAI (team key)".
    /// </summary>
    public string ProviderInstanceName { get; set; } = string.Empty;

    /// <summary>
    /// Which kind of provider it was, for its logo and its trust level.
    /// </summary>
    public LLMProviders ProviderType { get; set; } = LLMProviders.NONE;

    /// <summary>
    /// The exact ID of the model, for example gpt-5.1-2025-11-13.
    /// </summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>
    /// The name the provider gave the model, or an empty string when it gave none.
    /// </summary>
    public string ModelDisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Takes the snapshot of the configured provider which is about to write an answer, with its model.
    /// </summary>
    /// <param name="provider">The provider as configured in the settings.</param>
    /// <returns>The author of the answer.</returns>
    public static AnswerAuthor Of(AIStudio.Settings.Provider provider) => new()
    {
        ProviderId = provider.Id,
        ProviderInstanceName = provider.InstanceName,
        ProviderType = provider.UsedLLMProvider,
        ModelId = provider.Model.Id,
        ModelDisplayName = provider.Model.DisplayName ?? string.Empty,
    };

    /// <summary>
    /// Takes the snapshot of the provider and the model which are about to write an answer, for a request
    /// which holds the running provider only.
    /// </summary>
    /// <param name="provider">The provider which writes the answer.</param>
    /// <param name="model">The model which writes the answer.</param>
    /// <returns>The author of the answer.</returns>
    public static AnswerAuthor Of(IProvider provider, Model model) => new()
    {
        //
        // The ID of the provider as configured, which finds it in the settings again, with the icon a
        // configuration plugin may give it. IProvider.Id only names the kind of provider:
        //
        ProviderId = provider.ConfiguredProviderId,
        ProviderInstanceName = provider.InstanceName,
        ProviderType = provider.Provider,
        ModelId = model.Id,
        ModelDisplayName = model.DisplayName ?? string.Empty,
    };

    /// <summary>
    /// The name the answer shows as its author: the one the provider selection shows, which the user
    /// or the configuration plugin gave the combination of server and model, such as "EINSTEIN Qwen
    /// 3.8 Flash Next 180B". Without one, the display name of the model stands in, and its ID, the name
    /// on the backend, only when there is no name at all. A model which the host of the provider chooses
    /// has no ID worth showing either.
    /// </summary>
    /// <returns>The name of the author.</returns>
    public string ToAuthorName()
    {
        if (!string.IsNullOrWhiteSpace(this.ProviderInstanceName))
            return this.ProviderInstanceName;

        if (!string.IsNullOrWhiteSpace(this.ModelDisplayName))
            return this.ModelDisplayName;

        var model = new Model(this.ModelId, null);
        return model.IsSystemModel ? this.ProviderType.Name : model.ToString();
    }
}