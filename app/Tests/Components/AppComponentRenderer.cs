using System.Net;
using System.Text.RegularExpressions;

using AIStudio.AIOperations;
using AIStudio.AIOperations.MailTrust;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

using MudBlazor;
using MudBlazor.Services;

namespace AIStudio.Tests.Components;

/// <summary>
/// Renders components of the app to HTML, with the services their base classes ask for. No browser takes part.
/// </summary>
internal sealed partial class AppComponentRenderer : IAsyncDisposable
{
    private readonly FakeRuntime runtime = new(string.Empty);
    private readonly ComponentRecorder recorder = new();
    private readonly RustService rustService;
    private readonly ServiceProvider services;
    private readonly HtmlRenderer renderer;

    /// <param name="webImages">Loads the images of mails from the web, or null for the one of the app, which refuses the server of a test.</param>
    /// <param name="mailMarkings">Reads how mails are marked, or null for the one of the app, which finds no index in a test.</param>
    /// <param name="mailboxChanges">Changes mailboxes, or null for a test whose components show no such change.</param>
    /// <param name="mailTrust">Checks mails for warning signs of a fraud, or null for the one of the app, which finds no index in a test.</param>
    public AppComponentRenderer(MailWebImages? webImages = null, MailMarkingReader? mailMarkings = null, MailboxChangeService? mailboxChanges = null, MailTrustService? mailTrust = null)
    {
        this.rustService = new RustService(this.runtime);
        this.Settings = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.Settings.ConfigurationData.App.LanguageBehavior = LangBehavior.MANUAL;

        var serviceCollection = new ServiceCollection()
            .AddLogging()
            .AddSingleton(this.rustService)
            .AddSingleton(typeof(RuntimeInfoResponse), new RuntimeInfoResponse())
            .AddSingleton(this.Settings)
            .AddSingleton(MessageBus.INSTANCE)
            .AddSingleton<CircuitStateService>()
            .AddSingleton<AIGeneratedContentDisclosureService>()
            .AddSingleton<DatabaseClientProvider>()
            .AddSingleton(provider => mailMarkings ?? new MailMarkingReader(provider.GetRequiredService<DatabaseClientProvider>()))
            .AddSingleton<PromptInjectionGuardService>()
            .AddSingleton<AIOperationProviderResolver>()
            .AddSingleton<IAIOperation<MailTrustRequest, MailTrustResult>, MailTrustOperation>()
            .AddSingleton(provider => mailTrust ?? ActivatorUtilities.CreateInstance<MailTrustService>(provider))
            .AddSingleton(webImages ?? new MailWebImages(new HTMLParser(), NullLogger<MailWebImages>.Instance))
            .AddSingleton<IJSRuntime, NoBrowser>()
            .AddSingleton<NavigationManager, NoNavigation>()
            .AddSingleton<IComponentActivator>(this.recorder)
            .AddMudServices(configuration => configuration.PopoverOptions.CheckForPopoverProvider = false)
            .AddMudMarkdownServices();

        if (mailboxChanges is not null)
            serviceCollection.AddSingleton(mailboxChanges);

        this.services = serviceCollection.BuildServiceProvider();
        this.renderer = new HtmlRenderer(this.services, NullLoggerFactory.Instance);
    }

    /// <summary>
    /// The settings the components read, in US English.
    /// </summary>
    public SettingsManager Settings { get; }

    /// <summary>
    /// Switches the previews of the mailboxes on, and leaves only the given mailboxes in the settings.
    /// </summary>
    /// <param name="mailboxIds">The ids of the mailboxes.</param>
    public void UseMailboxes(params string[] mailboxIds)
    {
        this.Settings.ConfigurationData.App.EnabledPreviewFeatures = [PreviewFeatures.PRE_RAG_2024, PreviewFeatures.PRE_MAILBOXES_2026];
        this.Settings.ConfigurationData.Mailboxes = [..mailboxIds.Select(mailboxId => new DataSourceMailbox { Id = mailboxId })];
    }

    /// <summary>
    /// Renders a component once.
    /// </summary>
    /// <param name="parameters">The parameters of the component, by their name.</param>
    /// <returns>The HTML of the component.</returns>
    public Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters) where TComponent : IComponent => this.RenderAsync<TComponent>(parameters, static () => Task.CompletedTask);

    /// <summary>
    /// Renders a component, and once more after the user did something with it.
    /// </summary>
    /// <param name="parameters">The parameters of the component, by their name.</param>
    /// <param name="useAsync">What the user does. It raises the events of the components found with Find, e.g., those of a switch.</param>
    /// <returns>The HTML of the component afterward.</returns>
    public Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters, Func<Task> useAsync) where TComponent : IComponent => this.renderer.Dispatcher.InvokeAsync(async () =>
    {
        this.recorder.Components.Clear();
        var output = await this.renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
        await useAsync();
        return output.ToHtmlString();
    });

    /// <summary>
    /// Renders the content of the popover which is open in the component rendered last. Without a browser, MudBlazor shows none by itself.
    /// </summary>
    /// <remarks>
    /// Call it again to see what changed. The components of each call follow those of the calls before, see Find.
    /// </remarks>
    /// <returns>The HTML of the content.</returns>
    public async Task<string> RenderPopoverAsync()
    {
        var content = this.Find<MudPopover>().Single(popover => popover.Open).ChildContent;
        return (await this.renderer.RenderComponentAsync<PopoverContent>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(PopoverContent.ChildContent)] = content }))).ToHtmlString();
    }

    /// <summary>
    /// Finds the components of a type which the component rendered last is made of, in the order they appeared.
    /// </summary>
    public IReadOnlyList<TComponent> Find<TComponent>() where TComponent : IComponent => this.recorder.Components.OfType<TComponent>().ToList();

    /// <summary>
    /// The words of an HTML text as the user reads them, each run of white space as one space.
    /// </summary>
    public static string TextOf(string html) => WhiteSpace().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ").Trim();

    /// <summary>
    /// Whether an HTML text shows an icon. The icons are glyphs of a font, named 'lucide/' and the glyph, and the HTML holds only the glyph.
    /// </summary>
    public static bool ShowsIcon(string html, string icon) => TextOf(html).Contains(icon[(icon.IndexOf('/') + 1)..], StringComparison.Ordinal);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await this.renderer.DisposeAsync();
        await this.services.DisposeAsync();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    /// <summary>
    /// Creates the components the way Blazor does without it, and remembers them.
    /// </summary>
    private sealed class ComponentRecorder : IComponentActivator
    {
        public List<IComponent> Components { get; } = [];

        public IComponent CreateInstance(Type componentType)
        {
            var component = (IComponent)Activator.CreateInstance(componentType)!;
            this.Components.Add(component);
            return component;
        }
    }

    /// <summary>
    /// Shows the content of a popover.
    /// </summary>
    private sealed class PopoverContent : ComponentBase
    {
        [Parameter]
        public RenderFragment? ChildContent { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, this.ChildContent);
    }

    /// <summary>
    /// Stands in for the browser, which the services of MudBlazor ask for. Rendering alone calls no JavaScript.
    /// </summary>
    private sealed class NoBrowser : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => throw new NotSupportedException("The tests have no browser.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => this.InvokeAsync<TValue>(identifier, args);
    }

    /// <summary>
    /// Stands in for the navigation, which the list items of MudBlazor ask for, also those without a link. The tests stay on one page.
    /// </summary>
    private sealed class NoNavigation : NavigationManager
    {
        public NoNavigation() => this.Initialize("https://localhost/", "https://localhost/");
    }
}