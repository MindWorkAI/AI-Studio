using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Chat.Charts;

/// <summary>
/// Checks and cleans a chart spec which a model wrote, before it reaches a message.
/// </summary>
/// <remarks>
/// The spec comes from a model and is untrusted: every text gets cleaned, every number checked, and the
/// size limited. The rules follow the chart design system, e.g., a donut has five parts at most. The issues
/// name the fields as the model wrote them, so that it can correct its call.
/// </remarks>
public static partial class ChatChartValidator
{
    public const int MAX_TITLE_LENGTH = 160;
    public const int MAX_LABEL_LENGTH = 80;
    public const int MAX_UNIT_LENGTH = 40;
    public const int MAX_ENTRIES = 200;
    public const int MAX_SERIES = 8;
    public const int MAX_HEATMAP_ROWS = 50;
    public const int MAX_CELLS = 2000;
    public const int MAX_DONUT_PARTS = 5;
    public const int MAX_SCATTER_SERIES = 3;
    public const int MAX_KPI_FIGURES = 6;

    // Characters without a visible form, see CleanText:
    private const char LINE_SEPARATOR = '\u2028';
    private const char PARAGRAPH_SEPARATOR = '\u2029';
    private const char FIRST_EMBEDDING = '\u202A';
    private const char LAST_OVERRIDE = '\u202E';
    private const char FIRST_ISOLATE = '\u2066';
    private const char LAST_ISOLATE = '\u2069';

    /// <summary>
    /// Checks the spec and returns a cleaned copy of it, or the issues which keep it from being shown.
    /// </summary>
    /// <param name="spec">The spec as the model wrote it.</param>
    public static ChatChartValidation Check(ChatChartSpec spec)
    {
        var issues = new List<string>();
        var cleaned = Clean(spec);

        CheckTexts(cleaned, issues);
        CheckX(cleaned, issues);
        CheckSeries(cleaned, issues);
        CheckType(cleaned, issues);
        CheckHighlight(cleaned, issues);

        return issues.Count == 0 ? new(cleaned, []) : new(null, issues);
    }

    private static ChatChartSpec Clean(ChatChartSpec spec) => new()
    {
        Type = spec.Type,
        Title = CleanText(spec.Title),
        Subtitle = CleanOptionalText(spec.Subtitle),
        Unit = CleanOptionalText(spec.Unit),
        XAxis = spec.XAxis,
        XLabel = CleanOptionalText(spec.XLabel),
        X = [..spec.X.Select(CleanText)],
        Series = [..spec.Series.Select(series => new ChatChartSeries
        {
            Name = CleanText(series.Name),
            Data = [..series.Data],
        })],
        Highlight = CleanOptionalText(spec.Highlight),
    };

    /// <summary>
    /// Makes a text fit for a single line: the same characters as NFC, nothing which breaks the line or turns the
    /// direction of the text around, no space around it.
    /// </summary>
    /// <remarks>
    /// NFC, because the same letter may arrive decomposed, and two names which look the same have to be the same.
    /// A line break would end the table row or the anchor in the text of the answer. A character which overrides the
    /// direction of the text could show a name or a number backward, and everything after it as well.
    /// </remarks>
    private static string CleanText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var builder = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormC))
        {
            if (!TurnsDirection(character))
                builder.Append(char.IsControl(character) || character is LINE_SEPARATOR or PARAGRAPH_SEPARATOR ? ' ' : character);
        }

        return builder.ToString().Trim();
    }

    /// <summary>
    /// Whether the character starts or ends an embedding, an override, or an isolate of the bidirectional text
    /// algorithm. Arabic and Hebrew names read correctly without them.
    /// </summary>
    private static bool TurnsDirection(char character) => character is >= FIRST_EMBEDDING and <= LAST_OVERRIDE or >= FIRST_ISOLATE and <= LAST_ISOLATE;

    private static string? CleanOptionalText(string? text)
    {
        var cleaned = CleanText(text);
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static void CheckTexts(ChatChartSpec spec, List<string> issues)
    {
        if (spec.Title.Length == 0)
            issues.Add("`title` is missing: state what the chart shows.");
        else if (spec.Title.Length > MAX_TITLE_LENGTH)
            issues.Add($"`title` is longer than {MAX_TITLE_LENGTH} characters.");

        if (spec.Subtitle is { Length: > MAX_TITLE_LENGTH })
            issues.Add($"`subtitle` is longer than {MAX_TITLE_LENGTH} characters.");

        if (spec.Unit is { Length: > MAX_UNIT_LENGTH })
            issues.Add($"`unit` is longer than {MAX_UNIT_LENGTH} characters.");

        if (spec.XLabel is { Length: > MAX_LABEL_LENGTH })
            issues.Add($"`x_label` is longer than {MAX_LABEL_LENGTH} characters.");
    }

    private static void CheckX(ChatChartSpec spec, List<string> issues)
    {
        if (spec.X.Count == 0)
        {
            issues.Add("`x` is empty: give at least one entry.");
            return;
        }

        if (spec.X.Count > MAX_ENTRIES)
        {
            issues.Add($"`x` has {spec.X.Count} entries, but at most {MAX_ENTRIES} are allowed: aggregate the data first.");
            return;
        }

        for (var i = 0; i < spec.X.Count; i++)
        {
            if (spec.X[i].Length == 0)
                issues.Add($"`x[{i}]` is empty.");
            else if (spec.X[i].Length > MAX_LABEL_LENGTH)
                issues.Add($"`x[{i}]` is longer than {MAX_LABEL_LENGTH} characters.");
        }

        switch (spec.XAxis)
        {
            case ChatChartAxis.CATEGORY:
                var duplicate = spec.X.GroupBy(entry => entry, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
                if (duplicate is not null)
                    issues.Add($"`x` names the category \"{duplicate.Key}\" more than once: every category has to be unique.");

                break;

            case ChatChartAxis.TIME:
                CheckTimeAxis(spec.X, issues);
                break;

            case ChatChartAxis.NUMBER:
                CheckNumberAxis(spec, issues);
                break;
        }
    }

    private static void CheckTimeAxis(List<string> entries, List<string> issues)
    {
        if (entries.Count < 2)
        {
            issues.Add("A time axis needs at least two timestamps in `x`.");
            return;
        }

        DateTimeOffset? previous = null;
        for (var i = 0; i < entries.Count; i++)
        {
            if (!TryReadTimestamp(entries[i], out var timestamp))
            {
                issues.Add($"`x[{i}]` is no ISO 8601 timestamp with `Z` or an explicit UTC offset, e.g., 2026-03-01T00:00:00Z.");
                return;
            }

            if (previous is not null && timestamp <= previous)
            {
                issues.Add($"`x[{i}]` is not later than `x[{i - 1}]`: the timestamps have to increase strictly.");
                return;
            }

            previous = timestamp;
        }
    }

    /// <summary>
    /// Reads an ISO 8601 timestamp which states its offset: a timestamp without one would be read in the time zone
    /// of the user, which the model knows nothing about.
    /// </summary>
    public static bool TryReadTimestamp(string text, out DateTimeOffset timestamp)
    {
        timestamp = default;
        return TimestampWithOffset().IsMatch(text)
               && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp);
    }

    /// <summary>
    /// Reads a number of the x axis, written with a period as the decimal separator, as models write them.
    /// </summary>
    public static bool TryReadNumber(string text, out double number) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);

    private static void CheckNumberAxis(ChatChartSpec spec, List<string> issues)
    {
        double? previous = null;
        var mustIncrease = spec.Type is ChatChartType.LINE or ChatChartType.AREA;
        for (var i = 0; i < spec.X.Count; i++)
        {
            if (!TryReadNumber(spec.X[i], out var number))
            {
                issues.Add($"`x[{i}]` is no finite number; write numbers with a period as the decimal separator, e.g., 12.5.");
                return;
            }

            if (mustIncrease && previous is not null && number <= previous)
            {
                issues.Add($"`x[{i}]` is not greater than `x[{i - 1}]`: the numbers of a line or area chart have to increase strictly.");
                return;
            }

            previous = number;
        }
    }

    private static void CheckSeries(ChatChartSpec spec, List<string> issues)
    {
        if (spec.Series.Count == 0)
        {
            issues.Add("`series` is empty: give at least one series.");
            return;
        }

        var maxSeries = spec.Type is ChatChartType.HEATMAP ? MAX_HEATMAP_ROWS : MAX_SERIES;
        if (spec.Series.Count > maxSeries)
        {
            issues.Add(spec.Type is ChatChartType.HEATMAP
                ? $"`series` has {spec.Series.Count} rows, but a heatmap allows at most {MAX_HEATMAP_ROWS}."
                : $"`series` has {spec.Series.Count} series, but at most {MAX_SERIES} are allowed: merge the smallest ones into a series named \"Other\".");
            return;
        }

        if ((long)spec.Series.Count * spec.X.Count > MAX_CELLS)
        {
            issues.Add($"The chart has {spec.Series.Count * spec.X.Count} values, but at most {MAX_CELLS} are allowed: aggregate the data first.");
            return;
        }

        for (var i = 0; i < spec.Series.Count; i++)
        {
            var series = spec.Series[i];
            if (series.Name.Length == 0)
                issues.Add($"`series[{i}].name` is empty.");
            else if (series.Name.Length > MAX_LABEL_LENGTH)
                issues.Add($"`series[{i}].name` is longer than {MAX_LABEL_LENGTH} characters.");

            if (series.Data.Count != spec.X.Count)
                issues.Add($"`series[{i}].data` has {series.Data.Count} values, but `x` has {spec.X.Count} entries: give exactly one value per entry.");

            var notFinite = series.Data.FindIndex(value => !double.IsFinite(value));
            if (notFinite >= 0)
                issues.Add($"`series[{i}].data[{notFinite}]` is not a finite number.");
        }

        var duplicate = spec.Series.Where(series => series.Name.Length > 0).GroupBy(series => series.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            issues.Add($"`series` names \"{duplicate.Key}\" more than once: every series needs a unique name.");
    }

    private static void CheckType(ChatChartSpec spec, List<string> issues)
    {
        var name = spec.Type.ToString().ToLowerInvariant();
        switch (spec.Type)
        {
            case ChatChartType.DONUT:
                RequireCategories(spec, name, issues);
                RequireOneSeries(spec, name, issues);
                if (spec.X.Count > MAX_DONUT_PARTS)
                    issues.Add($"A donut chart shows at most {MAX_DONUT_PARTS} parts, but `x` has {spec.X.Count}: merge the smallest parts into one named \"Other\", or use a bar chart.");

                RequireNonNegative(spec, name, issues);
                if (spec.Series.Count == 1 && spec.Series[0].Data.Where(double.IsFinite).Sum() <= 0)
                    issues.Add("The values of a donut chart have to add up to more than zero.");

                break;

            case ChatChartType.KPI:
                RequireCategories(spec, name, issues);
                RequireOneSeries(spec, name, issues);
                if (spec.X.Count > MAX_KPI_FIGURES)
                    issues.Add($"A kpi chart shows at most {MAX_KPI_FIGURES} figures, but `x` has {spec.X.Count}.");

                break;

            case ChatChartType.SCATTER:
                if (spec.XAxis is not ChatChartAxis.NUMBER)
                    issues.Add("A scatter chart needs numbers on its x axis: set `x_axis` to `number`.");

                if (spec.Series.Count > MAX_SCATTER_SERIES)
                    issues.Add($"A scatter chart shows at most {MAX_SCATTER_SERIES} series.");

                break;

            case ChatChartType.STACKED:
                if (spec.XAxis is ChatChartAxis.NUMBER)
                    issues.Add("A stacked chart needs categories or timestamps on its x axis.");

                RequireNonNegative(spec, name, issues);
                break;

            case ChatChartType.BAR:
            case ChatChartType.HEATMAP:
                if (spec.XAxis is ChatChartAxis.NUMBER)
                    issues.Add($"A {name} chart needs categories or timestamps on its x axis.");

                break;

            case ChatChartType.HBAR:
                RequireCategories(spec, name, issues);
                break;
        }
    }

    private static void RequireCategories(ChatChartSpec spec, string name, List<string> issues)
    {
        if (spec.XAxis is not ChatChartAxis.CATEGORY)
            issues.Add($"A {name} chart needs categories on its x axis: set `x_axis` to `category`.");
    }

    private static void RequireOneSeries(ChatChartSpec spec, string name, List<string> issues)
    {
        if (spec.Series.Count != 1)
            issues.Add($"A {name} chart needs exactly one series, but `series` has {spec.Series.Count}.");
    }

    private static void RequireNonNegative(ChatChartSpec spec, string name, List<string> issues)
    {
        for (var i = 0; i < spec.Series.Count; i++)
        {
            var negative = spec.Series[i].Data.FindIndex(value => value < 0);
            if (negative < 0)
                continue;

            issues.Add($"`series[{i}].data[{negative}]` is negative, but a {name} chart shows only values of zero or more.");
            return;
        }
    }

    private static void CheckHighlight(ChatChartSpec spec, List<string> issues)
    {
        if (spec.Highlight is not null && !spec.X.Contains(spec.Highlight, StringComparer.Ordinal))
            issues.Add($"`highlight` names \"{spec.Highlight}\", which is no entry of `x`.");
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})$")]
    private static partial Regex TimestampWithOffset();
}