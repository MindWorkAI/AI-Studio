using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem;

public static class ToolCatalogItemExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolCatalogItemExtensions).Namespace, nameof(ToolCatalogItemExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolCatalogItemExtensions).Namespace, nameof(ToolCatalogItemExtensions));

    /// <param name="item">One entry of a tool selection.</param>
    extension(ToolCatalogItem item)
    {
        /// <summary>
        /// Whether a tool of the entry sends what it is given into the internet: to a search service, or
        /// to addresses the model chooses.
        /// </summary>
        /// <remarks>
        /// Selecting the entry selects all of its tools, so one such tool is enough. A tool which
        /// declares nothing counts as one, see IToolImplementation.OutboundData.
        /// </remarks>
        public bool ReachesTheInternet => item.Tools.Any(tool => tool.Implementation.OutboundData is ToolOutboundData.THIRD_PARTY_QUERIES or ToolOutboundData.MODEL_CHOSEN_ADDRESSES);

        /// <summary>
        /// Whether a tool of the entry has settings of its own.
        /// </summary>
        /// <remarks>
        /// Only then does a place offer to open its settings: for a tool without any, such as the
        /// mathematics, the settings would show nothing but its description.
        /// </remarks>
        public bool HasSettings => item.Tools.Any(tool => tool.Definition.SettingsSchema.Properties.Count > 0);

        /// <summary>
        /// Every reason why the entry is out of reach right now, as one text.
        /// </summary>
        /// <remarks>
        /// Several reasons can apply at once, such as a missing setting and a provider without the
        /// confidence the tool needs. One justified paragraph reads better than a stack of short lines.
        /// </remarks>
        /// <param name="providerConfidence">The confidence of the provider in use; with several, the lowest among them.</param>
        /// <param name="requiredOutboundData">Where the chat may still send data, because of the content it read.</param>
        /// <param name="settings">The settings of the app.</param>
        /// <param name="hasSeveralProviders">Whether several models work with the tools, e.g., in a comparison series.</param>
        /// <returns>The reasons, or an empty text when the entry can be selected.</returns>
        public string GetUnavailableText(ConfidenceLevel providerConfidence, OutboundDataRequirement requiredOutboundData, Data settings, bool hasSeveralProviders = false)
        {
            var reasons = new List<string>(4);
            if (!item.ConfigurationState.IsConfigured)
                reasons.Add(string.IsNullOrWhiteSpace(item.ConfigurationState.Message) ? TA("Required settings are missing. Configure this tool before enabling it.") : item.ConfigurationState.Message);

            if (!item.IsActive)
                reasons.Add(TA("This tool has been disabled by your organization."));

            if (!ToolSelectionRules.IsProviderConfidenceAllowed(providerConfidence, item.MinimumProviderConfidence))
                reasons.Add(string.Format(
                    hasSeveralProviders
                        ? TB("This tool requires provider confidence {0}. The selected provider with the lowest confidence has {1}.")
                        : TB("This tool requires provider confidence {0}. The selected provider has {1}."),
                    item.MinimumProviderConfidence.Name,
                    providerConfidence.Name));

            if (!ToolSelectionRules.IsOutboundDataAllowed(requiredOutboundData.Restriction, item))
                reasons.Add(requiredOutboundData.GetToolBlockedMessage(settings));

            return string.Join(' ', reasons);
        }
    }
}