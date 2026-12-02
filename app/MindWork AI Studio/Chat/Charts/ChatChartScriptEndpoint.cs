using AIStudio.Assistants.VisualBriefing;

namespace AIStudio.Chat.Charts;

/// <summary>
/// Serves the script of ECharts to the window, which draws the charts of chat answers with it.
/// </summary>
/// <remarks>
/// The app ships one copy of ECharts, embedded for the Visual Briefing, which inlines it into its
/// artifacts. The chat loads the same copy through this endpoint, see chat-chart.js, and only once it
/// shows its first chart. Like every request, this one passes AppAccessMiddleware first, so only the
/// window of the app gets the script.
/// </remarks>
internal static class ChatChartScriptEndpoint
{
    /// <summary>
    /// Where the window loads the script from, relative to the base of the app.
    /// </summary>
    public const string ROUTE = "/chat-chart/echarts.js";

    /// <param name="app">The web application.</param>
    extension(WebApplication app)
    {
        /// <summary>
        /// Maps the endpoint which serves the script of ECharts.
        /// </summary>
        public void MapChatChartScript() => app.MapGet(ROUTE, (HttpContext context) =>
        {
            if (VisualBriefingArtifactService.EChartsScript is not { } script)
                return Results.NotFound();

            context.Response.Headers.XContentTypeOptions = "nosniff";

            // The script changes only with a new version of the app, whose window starts anew:
            context.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.Text(script, "text/javascript; charset=utf-8");
        });
    }
}