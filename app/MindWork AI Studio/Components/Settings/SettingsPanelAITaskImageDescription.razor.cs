using AIStudio.Settings;

namespace AIStudio.Components.Settings;

public partial class SettingsPanelAITaskImageDescription : SettingsPanelBase
{
    /// <summary>
    /// The provider picked for the AI task when its model accepts no images, e.g., because somebody changed the model
    /// later or an organization named the wrong provider; null when nothing is wrong with the choice.
    /// </summary>
    private AIStudio.Settings.Provider? SelectedProviderWithoutImageInput
    {
        get
        {
            var provider = this.SettingsManager.GetProviderById(this.SettingsManager.ConfigurationData.ImageDescription.PreselectedProvider);
            return provider == AIStudio.Settings.Provider.NONE || provider.SupportsImageInput() ? null : provider;
        }
    }
}