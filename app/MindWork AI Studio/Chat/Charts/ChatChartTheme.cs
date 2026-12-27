namespace AIStudio.Chat.Charts;

/// <summary>
/// The colors of the chart design system, for a light or a dark app.
/// </summary>
/// <remarks>
/// Taken from the tokens of the "AI Studio Chart-Designsystem". The series palette has a fixed order and
/// is never cycled: the renderer refuses more series than it has slots, see ChatChartValidator. The dark
/// values are tested against the dark plot on their own; they are no inversion of the light ones.
/// </remarks>
public sealed record ChatChartTheme
{
    public required IReadOnlyList<string> Series { get; init; }

    public required string SeriesOther { get; init; }

    public required IReadOnlyList<string> Sequential { get; init; }

    public required string Sun { get; init; }

    public required string Message { get; init; }

    public required string Plot { get; init; }

    public required string PlotFooter { get; init; }

    public required string Tint { get; init; }

    public required string Border { get; init; }

    public required string Grid { get; init; }

    public required string Baseline { get; init; }

    public required string Ink { get; init; }

    public required string Text { get; init; }

    public required string TextSecondary { get; init; }

    public required string Muted { get; init; }

    public required string Forest { get; init; }

    public required string PaperInk { get; init; }

    public const string FONT_FAMILY = "Roboto, Helvetica, Arial, sans-serif";

    /// <summary>
    /// The text on the light steps of the sequential scale, which are the same in the light and the dark app.
    /// </summary>
    public const string TEXT_ON_LIGHT_CELL = "#172a24";

    /// <summary>
    /// The text on the dark steps of the sequential scale, which are the same in the light and the dark app.
    /// </summary>
    public const string TEXT_ON_DARK_CELL = "#fffefa";

    private static readonly IReadOnlyList<string> SEQUENTIAL = ["#ecf9ee", "#d3ecdb", "#b3d8c1", "#8dc2a5", "#67a986", "#438f6a", "#267450", "#14583d", "#0b3c2b"];

    public static readonly ChatChartTheme LIGHT = new()
    {
        Series = ["#046c46", "#d28157", "#2879aa", "#d4a73e", "#9b5b8d", "#7e903e", "#a04037", "#14a3a3"],
        SeriesOther = "#a3aea8",
        Sequential = SEQUENTIAL,
        Sun = "#f2d264",
        Message = "#fffefa",
        Plot = "#fffefa",
        PlotFooter = "#f7f1dc",
        Tint = "#e3efe7",
        Border = "#d6e2dc",
        Grid = "#e1eae5",
        Baseline = "#b8c9c0",
        Ink = "#172a24",
        Text = "#2c3f38",
        TextSecondary = "#4f635b",
        Muted = "#5e7169",
        Forest = "#164b3b",
        PaperInk = "#fffefa",
    };

    public static readonly ChatChartTheme DARK = new()
    {
        Series = ["#49a478", "#a25325", "#408ec0", "#b58d2d", "#98588a", "#849644", "#b14f45", "#25a6a6"],
        SeriesOther = "#6b7a73",
        Sequential = SEQUENTIAL,
        Sun = "#f2d264",
        Message = "#212d28",
        Plot = "#1b2622",
        PlotFooter = "#17211d",
        Tint = "#23402f",
        Border = "#2c3a34",
        Grid = "#2a3631",
        Baseline = "#44524b",
        Ink = "#e6eee9",
        Text = "#d5e0da",
        TextSecondary = "#b3c3ba",
        Muted = "#9fb1a8",
        Forest = "#e6eee9",
        PaperInk = "#172a24",
    };

    /// <summary>
    /// The theme for a light or a dark app.
    /// </summary>
    public static ChatChartTheme For(bool isDarkMode) => isDarkMode ? DARK : LIGHT;
}