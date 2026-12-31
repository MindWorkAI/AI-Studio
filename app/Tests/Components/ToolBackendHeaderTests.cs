using AIStudio.Components;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

using MudBlazor;
using MudBlazor.Extensions;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the header of a service in the tool settings shows, what its switch tells the dialog, and what becomes of a test.
/// </summary>
[TestFixture]
public sealed class ToolBackendHeaderTests
{
    private const string ON_LABEL = "On: the AI uses this database";
    private const string OFF_LABEL = "Off: the AI does not use this database";

    private const string NOT_TESTED = "Not tested yet.";

    private static readonly DateTimeOffset TESTED_AT = new(2026, 12, 31, 13, 5, 0, TimeSpan.Zero);

    private AppComponentRenderer renderer = null!;
    private Func<Action<ToolProgress>, CancellationToken, Task<ToolBackendTestResult>> testAsync = null!;
    private IReadOnlyDictionary<string, string>? testedSettings;

    [OneTimeSetUp]
    public void CreateRenderer() => this.renderer = new();

    [SetUp]
    public void ExpectNoTest()
    {
        this.testAsync = (_, _) => throw new AssertionException("Nobody asked for a test.");
        this.testedSettings = null;
    }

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

    [TestCase(false, true, false, true, TestName = "A database in use can be tested")]
    [TestCase(false, false, false, true, TestName = "A database which the user switched off can be tested")]
    [TestCase(true, true, false, true, TestName = "A database which the organization switched on can be tested")]
    [TestCase(true, false, false, false, TestName = "A database which the organization switched off gets no request")]
    [TestCase(false, true, true, false, TestName = "A tool which the organization switched off sends no request")]
    public async Task OnlyTheOrganizationKeepsFromTesting(bool isLocked, bool isSwitchedOn, bool isToolSwitchedOffByOrganization, bool mayTest)
    {
        var text = TextOf(await this.RenderAsync(new()
        {
            [nameof(ToolBackendHeader.IsLocked)] = isLocked,
            [nameof(ToolBackendHeader.IsSwitchedOn)] = isSwitchedOn,
            [nameof(ToolBackendHeader.IsToolSwitchedOffByOrganization)] = isToolSwitchedOffByOrganization,
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.TestButtons, Has.Count.EqualTo(mayTest ? 1 : 0));
            Assert.That(text.Contains(NOT_TESTED, StringComparison.Ordinal), Is.EqualTo(mayTest));
        }
    }

    [Test]
    public async Task ATestUsesTheSettingsOfTheDialogAndTellsItTheResult()
    {
        var settings = new Dictionary<string, string> { ["paperbase.key"] = "not saved yet" };
        var result = ResultOf(ToolBackendCheckOutcome.AVAILABLE, ToolBackendCheckOutcome.UNREACHABLE);
        var tests = new List<DataToolBackendTest>();
        this.testAsync = (_, _) => Task.FromResult(result);
        var startedAt = DateTimeOffset.UtcNow;
        await this.RenderAsync(new()
        {
            [nameof(ToolBackendHeader.SettingsValues)] = settings,
            [nameof(ToolBackendHeader.LastTestChanged)] = EventCallback.Factory.Create<DataToolBackendTest>(this, tests.Add),
        }, this.PressTestAsync);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.testedSettings, Is.SameAs(settings));
            Assert.That(tests.Single().Checks, Is.EqualTo(result.Checks));
            Assert.That(tests.Single().TestedAtUtc, Is.InRange(startedAt, DateTimeOffset.UtcNow));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task TheLastTestNamesEachServerItsTimeAndWhetherItIsKept(bool isSaved)
    {
        var html = await this.RenderAsync(new()
        {
            [nameof(ToolBackendHeader.LastTest)] = TestOf(ToolBackendCheckOutcome.AVAILABLE, ToolBackendCheckOutcome.UNREACHABLE),
            [nameof(ToolBackendHeader.IsLastTestSaved)] = isSaved,
        });

        var text = TextOf(html);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Search (api.paperbase.example.org): available").And.Contain("Full texts (paperbase.example.org): could not be reached"));
            Assert.That(text, Does.Contain($"Tested on {TextOf(TESTED_AT.ToLocalTime().ToString("g", I18N.I.Culture))}."));
            Assert.That(text, Does.Contain("ask your IT department to allow the access").And.Not.Contain(NOT_TESTED));
            Assert.That(text.Contains("AI Studio keeps this result once you save.", StringComparison.Ordinal), Is.Not.EqualTo(isSaved));
            Assert.That(ShowsIcon(html, AppIcons.SUCCESS), Is.True);
            Assert.That(ShowsIcon(html, AppIcons.ERROR), Is.True);
        }
    }

    [Test]
    public async Task WhatANewerVersionTestedIsShownAsUnknown()
    {
        var html = await this.RenderAsync(new() { [nameof(ToolBackendHeader.LastTest)] = new DataToolBackendTest { TestedAtUtc = TESTED_AT, Checks = [new() { Server = "files.paperbase.example.org" }] } });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain("Other content (files.paperbase.example.org): unknown result"));
            Assert.That(ShowsIcon(html, AppIcons.SUCCESS), Is.False);
        }
    }

    [Test]
    public async Task WhenEverythingAnswersNobodyHasToAskAnyone()
    {
        var html = await this.RenderAsync(new() { [nameof(ToolBackendHeader.LastTest)] = TestOf(ToolBackendCheckOutcome.AVAILABLE, ToolBackendCheckOutcome.AVAILABLE) });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Not.Contain("IT department"));
            Assert.That(ShowsIcon(html, AppIcons.ERROR), Is.False);
        }
    }

    [Test]
    public async Task APostponedTestLeavesTheEarlierResult()
    {
        var tests = new List<DataToolBackendTest>();
        this.testAsync = (_, _) => Task.FromResult(ToolBackendTestResult.Postponed("PaperBase refused access."));
        var text = TextOf(await this.RenderAsync(new()
        {
            [nameof(ToolBackendHeader.LastTest)] = TestOf(ToolBackendCheckOutcome.AVAILABLE, ToolBackendCheckOutcome.AVAILABLE),
            [nameof(ToolBackendHeader.LastTestChanged)] = EventCallback.Factory.Create<DataToolBackendTest>(this, tests.Add),
        }, this.PressTestAsync));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("The test could not be completed. PaperBase refused access.").And.Contain("Search (api.paperbase.example.org): available"));
            Assert.That(tests, Is.Empty);
        }
    }

    [Test]
    public async Task WhoeverWaitsReadsWhatForAndCannotStartASecondTest()
    {
        var answer = new TaskCompletionSource<ToolBackendTestResult>();
        this.testAsync = (reportProgress, _) =>
        {
            reportProgress(new("Waiting for PaperBase"));
            return answer.Task;
        };

        Task? test = null;
        var text = TextOf(await this.RenderAsync([], () =>
        {
            test = this.PressTestAsync();
            return Task.CompletedTask;
        }));

        var isDisabled = this.TestButtons.Single().Disabled;
        answer.SetResult(ResultOf(ToolBackendCheckOutcome.AVAILABLE, ToolBackendCheckOutcome.AVAILABLE));
        await test!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Waiting for PaperBase"));
            Assert.That(isDisabled, Is.True);
        }
    }

    [Test]
    public async Task ClosingTheDialogEndsTheTest()
    {
        this.testAsync = async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return ResultOf(ToolBackendCheckOutcome.AVAILABLE, ToolBackendCheckOutcome.AVAILABLE);
        };

        Task? test = null;
        var text = TextOf(await this.renderer.RenderAsync<ClosableDialog>(this.CompleteParameters([]), () =>
        {
            test = this.PressTestAsync();
            this.renderer.Find<ClosableDialog>().Single().Close();
            return Task.CompletedTask;
        }));

        await test!.WaitAsync(TimeSpan.FromSeconds(10));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Is.Empty, "The header is gone.");
            Assert.That(test.IsCompletedSuccessfully, Is.True, "Nobody is told about a test which nobody waits for.");
        }
    }

    private static ToolBackendTestResult ResultOf(ToolBackendCheckOutcome search, ToolBackendCheckOutcome fullTexts) => ToolBackendTestResult.Of(
    [
        new() { Part = ToolBackendPart.SEARCH, Server = "api.paperbase.example.org", Outcome = search },
        new() { Part = ToolBackendPart.FULL_TEXTS, Server = "paperbase.example.org", Outcome = fullTexts },
    ]);

    private static DataToolBackendTest TestOf(ToolBackendCheckOutcome search, ToolBackendCheckOutcome fullTexts) => new() { TestedAtUtc = TESTED_AT, Checks = [..ResultOf(search, fullTexts).Checks] };

    /// <summary>
    /// The button which starts a test, if there is one. The links of the database are buttons as well.
    /// </summary>
    private List<MudButton> TestButtons => this.renderer.Find<MudButton>().Where(button => button.Href is null).ToList();

    private Task PressTestAsync() => this.TestButtons.Single().OnClick.InvokeAsync();

    private MudSwitch<bool> Switch => this.renderer.Find<MudSwitch<bool>>().Single();

    private Task<string> RenderAsync(Dictionary<string, object?> parameters) => this.RenderAsync(parameters, () => Task.CompletedTask);

    private Task<string> RenderAsync(Dictionary<string, object?> parameters, Func<Task> useAsync) => this.renderer.RenderAsync<ToolBackendHeader>(this.CompleteParameters(parameters), useAsync);

    /// <summary>
    /// Adds the service and its texts to the parameters of the header, which are the same for every test.
    /// </summary>
    private Dictionary<string, object?> CompleteParameters(Dictionary<string, object?> parameters)
    {
        parameters[nameof(ToolBackendHeader.Backend)] = new ToolBackend("PaperBase", "paperbase.enabled", "ON", "OFF", value => value is not "OFF", (settingsValues, reportProgress, token) =>
        {
            this.testedSettings = settingsValues;
            return this.testAsync(reportProgress, token);
        });
        parameters[nameof(ToolBackendHeader.Description)] = "What the database learns.";
        parameters[nameof(ToolBackendHeader.Links)] = new List<ToolSettingsGroupLink> { new("Terms", "https://paperbase.example.org/terms") };
        parameters[nameof(ToolBackendHeader.Options)] = new List<ToolSettingsOption> { new("OFF", OFF_LABEL), new("ON", ON_LABEL) };
        return parameters;
    }

    /// <summary>
    /// Shows the header until the user closes the dialog. Blazor then disposes the header, once, as in the app.
    /// </summary>
    private sealed class ClosableDialog : ComponentBase
    {
        private bool isClosed;

        /// <summary>
        /// The parameters of the header.
        /// </summary>
        [Parameter(CaptureUnmatchedValues = true)]
        public Dictionary<string, object> HeaderParameters { get; set; } = [];

        /// <summary>
        /// Closes the dialog.
        /// </summary>
        public void Close()
        {
            this.isClosed = true;
            this.StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (this.isClosed)
                return;

            builder.OpenComponent<ToolBackendHeader>(0);
            builder.AddMultipleAttributes(1, this.HeaderParameters);
            builder.CloseComponent();
        }
    }
}