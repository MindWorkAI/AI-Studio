using AIStudio.Components;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

using MudBlazor;
using MudBlazor.Extensions;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the header of a service in the tool settings shows, and what its switch tells the dialog.
/// </summary>
[TestFixture]
public sealed class ToolBackendHeaderTests
{
    private const string ON_LABEL = "On: the AI uses this database";
    private const string OFF_LABEL = "Off: the AI does not use this database";

    private static readonly ToolBackend BACKEND = new("PaperBase", "paperbase.enabled", "ON", "OFF", value => value is not "OFF");

    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer() => this.renderer = new();

    [OneTimeTearDown]
    public async Task DisposeRendererAsync() => await this.renderer.DisposeAsync();

    [TestCase(true, ON_LABEL, OFF_LABEL)]
    [TestCase(false, OFF_LABEL, ON_LABEL)]
    public async Task TheSwitchSaysWhatApplies(bool isSwitchedOn, string shownLabel, string otherLabel)
    {
        var text = TextOf(await this.RenderAsync(new() { [nameof(ToolBackendHeader.IsSwitchedOn)] = isSwitchedOn }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("PaperBase").And.Contain("Terms").And.Contain("What the database learns."));
            Assert.That(text, Does.Contain(shownLabel).And.Not.Contain(otherLabel));
            Assert.That(this.Switch.GetState(field => field.Value), Is.EqualTo(isSwitchedOn));
            Assert.That(this.Switch.Disabled, Is.False);
        }
    }

    [TestCase(false, true, "By default, this switch is on.")]
    [TestCase(false, false, "By default, this switch is off.")]
    [TestCase(true, true, "Your organization suggests keeping this switch on.")]
    [TestCase(true, false, "Your organization suggests keeping this switch off.")]
    public async Task TheUserReadsWhichPositionIsTheDefault(bool isDefaultOfOrganization, bool isSwitchedOnByDefault, string expectedNotice)
    {
        var text = TextOf(await this.RenderAsync(new()
        {
            [nameof(ToolBackendHeader.IsDefaultOfOrganization)] = isDefaultOfOrganization,
            [nameof(ToolBackendHeader.IsSwitchedOnByDefault)] = isSwitchedOnByDefault,
        }));

        Assert.That(text, Does.Contain(expectedNotice));
    }

    [Test]
    public async Task ASwitchOfTheOrganizationIsLockedAndNamesNoDefault()
    {
        var html = await this.RenderAsync(new() { [nameof(ToolBackendHeader.IsLocked)] = true });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Switch.Disabled, Is.True);
            Assert.That(ShowsIcon(html, AppIcons.LOCK), Is.True);
            Assert.That(TextOf(html), Does.Not.Contain("By default"), "The user cannot go back to it.");
        }
    }

    [Test]
    public async Task UsingTheSwitchTellsTheDialog()
    {
        var positions = new List<bool>();
        await this.RenderAsync(new()
        {
            [nameof(ToolBackendHeader.IsSwitchedOn)] = true,
            [nameof(ToolBackendHeader.IsSwitchedOnChanged)] = EventCallback.Factory.Create<bool>(this, positions.Add),
        }, () => this.Switch.ValueChanged.InvokeAsync(false));

        Assert.That(positions, Is.EqualTo(new[] { false }));
    }

    private MudSwitch<bool> Switch => this.renderer.Find<MudSwitch<bool>>().Single();

    private Task<string> RenderAsync(Dictionary<string, object?> parameters) => this.RenderAsync(parameters, () => Task.CompletedTask);

    private Task<string> RenderAsync(Dictionary<string, object?> parameters, Func<Task> useAsync)
    {
        parameters[nameof(ToolBackendHeader.Backend)] = BACKEND;
        parameters[nameof(ToolBackendHeader.Description)] = "What the database learns.";
        parameters[nameof(ToolBackendHeader.Links)] = new List<ToolSettingsGroupLink> { new("Terms", "https://paperbase.example.org/terms") };
        parameters[nameof(ToolBackendHeader.Options)] = new List<ToolSettingsOption> { new("OFF", OFF_LABEL), new("ON", ON_LABEL) };
        return this.renderer.RenderAsync<ToolBackendHeader>(parameters, useAsync);
    }
}