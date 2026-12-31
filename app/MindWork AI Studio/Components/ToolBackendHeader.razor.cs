using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The header of the settings of one service which a tool asks, such as a database: its name and links, the switch which
/// decides whether the AI uses it, and what the user should know about it.
/// </summary>
/// <remarks>
/// It reads and stores no settings itself. The settings dialog keeps the position of the switch among the other values and
/// saves all of them together, see ToolBackend.FindValueToStore.
/// </remarks>
public partial class ToolBackendHeader : MSGComponentBase
{
    /// <summary>
    /// The service.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolBackend Backend { get; set; } = null!;

    /// <summary>
    /// The pages of the operator which help to decide about the service.
    /// </summary>
    [Parameter]
    public IReadOnlyList<ToolSettingsGroupLink> Links { get; set; } = [];

    /// <summary>
    /// What the user should know about the service, such as what it learns.
    /// </summary>
    [Parameter]
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// The values of the switch with their texts, of which the label shows the one which applies.
    /// </summary>
    [Parameter]
    public IReadOnlyList<ToolSettingsOption> Options { get; set; } = [];

    [Parameter]
    public bool IsSwitchedOn { get; set; }

    [Parameter]
    public EventCallback<bool> IsSwitchedOnChanged { get; set; }

    /// <summary>
    /// Whether the organization fixed the switch.
    /// </summary>
    [Parameter]
    public bool IsLocked { get; set; }

    /// <summary>
    /// The position of the switch while the user chose none.
    /// </summary>
    [Parameter]
    public bool IsSwitchedOnByDefault { get; set; }

    /// <summary>
    /// Whether the default is one which the organization suggests, rather than that of the tool.
    /// </summary>
    [Parameter]
    public bool IsDefaultOfOrganization { get; set; }

    private string SwitchLabel => this.Options.FirstOrDefault(option => option.Value == this.Backend.GetSwitchValue(this.IsSwitchedOn))?.Label ?? this.Backend.Name;

    /// <summary>
    /// Which position is the default, so that the user finds back to it. A locked switch has none for the user.
    /// </summary>
    private string GetDefaultNotice() => (this.IsLocked, this.IsDefaultOfOrganization, this.IsSwitchedOnByDefault) switch
    {
        (true, _, _) => string.Empty,
        (_, true, true) => TA("Your organization suggests keeping this switch on. You can change it."),
        (_, true, false) => TA("Your organization suggests keeping this switch off. You can change it."),
        (_, false, true) => T("By default, this switch is on."),
        (_, false, false) => T("By default, this switch is off."),
    };
}