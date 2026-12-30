using System.Net;
using System.Text.RegularExpressions;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;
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
    private readonly RustService rustService;
    private readonly ServiceProvider services;
    private readonly HtmlRenderer renderer;

    public AppComponentRenderer()
    {
        this.rustService = new RustService(this.runtime);
        this.Settings = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.Settings.ConfigurationData.App.LanguageBehavior = LangBehavior.MANUAL;

        this.services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(this.rustService)
            .AddSingleton(typeof(RuntimeInfoResponse), new RuntimeInfoResponse())
            .AddSingleton(this.Settings)
            .AddSingleton(MessageBus.INSTANCE)
            .AddSingleton<CircuitStateService>()
            .AddSingleton<AIGeneratedContentDisclosureService>()
            .AddSingleton<DatabaseClientProvider>()
            .AddSingleton<IJSRuntime, NoBrowser>()
            .AddSingleton<NavigationManager, NoNavigation>()
            .AddMudServices(configuration => configuration.PopoverOptions.CheckForPopoverProvider = false)
            .AddMudMarkdownServices()
            .BuildServiceProvider();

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
    public Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters) where TComponent : IComponent => this.renderer.Dispatcher.InvokeAsync(async () =>
    {
        var output = await this.renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
        return output.ToHtmlString();
    });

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