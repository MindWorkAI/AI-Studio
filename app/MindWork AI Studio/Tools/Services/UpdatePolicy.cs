using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Services;

public sealed class UpdatePolicy(SettingsManager settingsManager, RuntimeInfoResponse runtimeInfo, NewestInstalledVersion newestInstalledVersion)
{
    public UpdatePolicyMode CurrentMode => settingsManager.ConfigurationData.App.UpdateInterval is UpdateInterval.DISABLE_UPDATES
        ? UpdatePolicyMode.ENTERPRISE_DISABLED
        : runtimeInfo.LinuxPackageType switch
        {
            LinuxPackageType.FLATPAK => UpdatePolicyMode.FLATPAK,
            _ => runtimeInfo.InstallationKind switch
            {
                //
                // The runtime already refuses to update these installations. We mirror its decision
                // here so that the UI explains the situation instead of offering update actions that
                // would silently do nothing:
                //
                InstallationKind.MANAGED => UpdatePolicyMode.MANAGED_INSTALLATION,
                InstallationKind.UNSUPPORTED_LOCATION => UpdatePolicyMode.UNSUPPORTED_INSTALLATION_LOCATION,
                InstallationKind.DEVELOPMENT => UpdatePolicyMode.DEVELOPMENT,
                _ => UpdatePolicyMode.SELF_UPDATE
            }
        };

    public bool AllowsManualChecks => this.CurrentMode is UpdatePolicyMode.SELF_UPDATE;

    public bool AllowsAutomaticChecks => this.CurrentMode is UpdatePolicyMode.SELF_UPDATE &&
        settingsManager.ConfigurationData.App.UpdateInterval is not UpdateInterval.NO_CHECK;

    public bool AllowsInstallations => this.CurrentMode is UpdatePolicyMode.SELF_UPDATE;

    /// <summary>
    /// Checks whether AI Studio only offers an update, although it is set to install updates by itself.
    /// </summary>
    /// <remarks>
    /// Somebody may go back to an older version, because the newest one has a serious bug. The older
    /// version must not install that version again a few seconds later, so it only offers whatever was
    /// already installed on this computer. A newer version, such as the one with the fix, installs by
    /// itself again.<br/><br/>
    ///
    /// When an organization locks the setting, its choice applies to every version: its IT takes care
    /// of a faulty one. An editable default leaves the choice to the user, so it counts like a choice
    /// of the user. A lock is only reliable once the plugins were loaded, cf.
    /// <see cref="PluginFactory.WaitForFirstLoadAsync(CancellationToken)"/>.
    /// </remarks>
    /// <param name="offeredVersion">The version of the update.</param>
    /// <returns>True when the user has to start the installation, although updates install by themselves.</returns>
    public async Task<bool> HoldsBackAutomaticInstallationAsync(string offeredVersion)
    {
        if (settingsManager.ConfigurationData.App.UpdateInstallation is not UpdateInstallation.AUTOMATIC)
            return false;

        if (ManagedConfiguration.TryGet(x => x.App, x => x.UpdateInstallation, out var meta) && meta.IsLocked)
            return false;

        return await newestInstalledVersion.WasThisOrNewerInstalledAsync(offeredVersion);
    }
}