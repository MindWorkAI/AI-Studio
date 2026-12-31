using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The header of the settings of one service which a tool asks, such as a database: its name and links, the switch which
/// decides whether the AI uses it, a test whether it answers, and what the user should know about it.
/// </summary>
/// <remarks>
/// It reads and stores no settings itself. The settings dialog keeps the position of the switch among the other values and
/// saves all of them together, see ToolBackend.FindValueToStore.<br/><br/>
/// A test ends with the dialog: whoever closes it no longer waits for the result. The dialog keeps the result of a test
/// only when the user saves, like everything else they do there.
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

    /// <summary>
    /// Whether the organization switched off the whole tool.
    /// </summary>
    [Parameter]
    public bool IsToolSwitchedOffByOrganization { get; set; }

    /// <summary>
    /// The settings of the tool as they stand in the dialog, which the test uses.
    /// </summary>
    [Parameter]
    public IReadOnlyDictionary<string, string> SettingsValues { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// What the last test showed, or null when there was none.
    /// </summary>
    [Parameter]
    public DataToolBackendTest? LastTest { get; set; }

    /// <summary>
    /// Called when a test showed something, so that the dialog passes it on as the last test. A postponed test shows nothing.
    /// </summary>
    [Parameter]
    public EventCallback<DataToolBackendTest> LastTestChanged { get; set; }

    /// <summary>
    /// Whether the last test is in the settings already.
    /// </summary>
    [Parameter]
    public bool IsLastTestSaved { get; set; } = true;

    private readonly CancellationTokenSource testCancellation = new();

    private string postponedBecause = string.Empty;
    private string progressText = string.Empty;
    private bool isTesting;

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.testCancellation.Cancel();
        this.testCancellation.Dispose();
        base.DisposeResources();
    }

    #endregion

    /// <summary>
    /// Whether the user may test the service.
    /// </summary>
    /// <remarks>
    /// Also one which the user switched off, to find out whether switching it on is worth it. When the organization
    /// switched it off, or the whole tool, nothing is to be sent there, not even a test.
    /// </remarks>
    private bool MayTest => !this.IsToolSwitchedOffByOrganization && (!this.IsLocked || this.IsSwitchedOn);

    /// <summary>
    /// Whether a server did not answer as expected. A network which blocks a server may also answer in its place.
    /// </summary>
    private static bool HasFailedCheck(DataToolBackendTest test) => test.Checks.Any(check => check.Outcome is ToolBackendCheckOutcome.UNREACHABLE or ToolBackendCheckOutcome.TIMED_OUT or ToolBackendCheckOutcome.ERROR);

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

    private async Task TestAsync()
    {
        if (this.isTesting)
            return;

        // Taken before the test runs, since a source which was disposed meanwhile hands out no token:
        var token = this.testCancellation.Token;
        this.isTesting = true;
        this.postponedBecause = string.Empty;
        this.progressText = T("Waiting for an answer");
        try
        {
            var result = await this.Backend.TestAsync(this.SettingsValues, this.ShowProgress, token);

            // A test which had to wait says nothing about the connection, so the earlier result stays:
            this.postponedBecause = result.PostponedBecause;
            if (result.Checks.Count > 0)
                await this.LastTestChanged.InvokeAsync(new() { TestedAtUtc = DateTimeOffset.UtcNow, Checks = [..result.Checks] });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The dialog was closed, so nobody waits for the result.
        }
        finally
        {
            this.isTesting = false;
        }
    }

    private void ShowProgress(ToolProgress progress) => this.InvokeAsync(() =>
    {
        this.progressText = progress.Phase;
        this.StateHasChanged();
    }).Observe($"{nameof(ToolBackendHeader)}: showing the progress of a test");

    private string DescribeTime(DataToolBackendTest test)
    {
        var time = string.Format(T("Tested on {0}."), test.TestedAtUtc.ToLocalTime().ToString("g", I18N.I.Culture));
        return this.IsLastTestSaved ? time : $"{time} {TA("AI Studio keeps this result once you save.")}";
    }

    private string Describe(ToolBackendCheck check)
    {
        var part = check.Part switch
        {
            ToolBackendPart.SEARCH => T("Search"),
            ToolBackendPart.FULL_TEXTS => T("Full texts"),

            _ => T("Other content"),
        };

        var outcome = check.Outcome switch
        {
            ToolBackendCheckOutcome.AVAILABLE => T("available"),
            ToolBackendCheckOutcome.UNREACHABLE => T("could not be reached"),
            ToolBackendCheckOutcome.TIMED_OUT => T("did not answer in time"),
            ToolBackendCheckOutcome.ERROR => T("gave an unexpected answer"),

            _ => T("unknown result"),
        };

        return $"{part} ({check.Server}): {outcome}";
    }

    private static string GetIcon(ToolBackendCheckOutcome outcome) => outcome switch
    {
        ToolBackendCheckOutcome.AVAILABLE => AppIcons.SUCCESS,
        ToolBackendCheckOutcome.UNKNOWN => AppIcons.WARNING,

        _ => AppIcons.ERROR,
    };

    private static Color GetColor(ToolBackendCheckOutcome outcome) => outcome switch
    {
        ToolBackendCheckOutcome.AVAILABLE => Color.Success,
        ToolBackendCheckOutcome.UNKNOWN => Color.Warning,

        _ => Color.Error,
    };
}