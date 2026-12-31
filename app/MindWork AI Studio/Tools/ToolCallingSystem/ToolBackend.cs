namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// One of the services which a tool asks, such as a database, as the settings dialog shows it, see IToolBackendHost.
/// </summary>
/// <remarks>
/// The switch is a field of the settings like any other: an organization presets or locks it by its name, and the export
/// takes it along. Only the dialog shows it in another way.
/// </remarks>
/// <param name="Name">The name of the service, as its operator writes it.</param>
/// <param name="SwitchField">The field which holds the position of the switch.</param>
/// <param name="OnValue">What the field holds while the switch is on.</param>
/// <param name="OffValue">What the field holds while the switch is off.</param>
/// <param name="ReadSwitch">Tells whether a value of the field switches the service on. An empty value stands for the default of the tool.</param>
/// <param name="TestAsync">
/// Finds out whether the service answers, with the settings of the tool as they stand in the dialog, also those not saved
/// yet. It sends a fixed request, never anything of the user, keeps to the limits of the operator, and reports what it waits
/// for. It throws only when it is cancelled.
/// </param>
public sealed record ToolBackend(string Name, string SwitchField, string OnValue, string OffValue, Func<string?, bool> ReadSwitch, Func<IReadOnlyDictionary<string, string>, Action<ToolProgress>, CancellationToken, Task<ToolBackendTestResult>> TestAsync)
{
    /// <summary>
    /// Whether the switch is on.
    /// </summary>
    /// <param name="settingsValues">The settings of the tool.</param>
    public bool IsSwitchedOn(IReadOnlyDictionary<string, string> settingsValues) => this.ReadSwitch(settingsValues.GetValueOrDefault(this.SwitchField));

    /// <summary>
    /// What the field holds for a position of the switch.
    /// </summary>
    /// <param name="isOn">Whether the switch is on.</param>
    public string GetSwitchValue(bool isOn) => isOn ? this.OnValue : this.OffValue;

    /// <summary>
    /// What to store for the switch, or null when nothing is to be stored.
    /// </summary>
    /// <remarks>
    /// A switch in the position of the default stores nothing, so that a later preset of the organization or a changed
    /// default reaches the user again. A default which nobody knows, such as a misspelled one, switches the service off
    /// but equals no position, so the user can still replace it by either of them.
    /// </remarks>
    /// <param name="settingsValues">The settings of the tool, as the user left them.</param>
    /// <param name="defaultValue">The value which applies when nothing is stored: the preset of the organization, or the default of the tool.</param>
    public string? FindValueToStore(IReadOnlyDictionary<string, string> settingsValues, string defaultValue)
    {
        var value = this.GetSwitchValue(this.IsSwitchedOn(settingsValues));
        return string.Equals(value, defaultValue, StringComparison.Ordinal) ? null : value;
    }
}