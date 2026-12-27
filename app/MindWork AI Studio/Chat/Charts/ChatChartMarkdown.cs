using System.Globalization;
using System.Text;

namespace AIStudio.Chat.Charts;

/// <summary>
/// Writes the part of an answer's text which stands for a chart: an anchor with its ID, its title, and a
/// Markdown table of its data.
/// </summary>
/// <remarks>
/// The text of an answer is canonical. Copying, exporting to a file, sending it on, the ERI, and the model
/// in a later message all read the text, so they all get the table, and an exported table even becomes a
/// CSV file of its own. Only the chat view finds the anchor and shows the chart in place of the table:
/// <code>
/// &lt;!-- aistudio-chart:c1 --&gt;
/// **Sales 2025** · per quarter
///
/// | Quarter | Product A (million EUR) |
/// |---|---|
/// | Q1 | 12 |
/// </code>
/// The anchor is an HTML comment. AI Studio renders no HTML of an answer, though: both the chat and the exports
/// would show the comment as text. Whatever leaves the chat therefore goes without the anchors, see
/// StringExtensions.RemoveTextNotMeantOutsideTheChat.
/// </remarks>
public static class ChatChartMarkdown
{
    private const string ANCHOR_START = "<!-- aistudio-chart:";
    private const string ANCHOR_END = " -->";
    private const int MAX_ID_LENGTH = 32;

    /// <summary>
    /// The characters which mean something in Markdown inside a line or a table cell, and which a text of the
    /// model therefore gets escaped with a backslash.
    /// </summary>
    private const string MARKDOWN_CHARACTERS = "\\`*_[]<>|#~$";

    /// <summary>
    /// Whether the text is a valid ID of a chart: lowercase ASCII letters, digits, and hyphens.
    /// </summary>
    /// <remarks>
    /// The app gives the IDs, never the model. Anything else might end the comment of the anchor.
    /// </remarks>
    public static bool IsValidId(string? id) =>
        id is { Length: > 0 and <= MAX_ID_LENGTH } && id.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    /// <summary>
    /// Returns the anchor which names the chart in the text of the answer.
    /// </summary>
    public static string Anchor(string id)
    {
        if (!IsValidId(id))
            throw new ArgumentException($"'{id}' is no valid chart ID.", nameof(id));

        return $"{ANCHOR_START}{id}{ANCHOR_END}";
    }

    /// <summary>
    /// Reads the ID of a chart from a line of the text, when the line is an anchor.
    /// </summary>
    /// <param name="line">A line of the text, with or without space around it.</param>
    /// <param name="id">The ID of the chart, when the line is an anchor.</param>
    public static bool TryReadAnchor(ReadOnlySpan<char> line, out string id)
    {
        id = string.Empty;
        var trimmed = line.Trim();
        if (!trimmed.StartsWith(ANCHOR_START, StringComparison.Ordinal) || !trimmed.EndsWith(ANCHOR_END, StringComparison.Ordinal))
            return false;

        var candidate = trimmed[ANCHOR_START.Length..^ANCHOR_END.Length].ToString();
        if (!IsValidId(candidate))
            return false;

        id = candidate;
        return true;
    }

    /// <summary>
    /// Leaves out the lines which are anchors, e.g., for the raw text the chat shows while an answer streams.
    /// </summary>
    /// <returns>The text without its anchors, or the very same instance when it holds none.</returns>
    public static string WithoutAnchors(string text)
    {
        if (!text.Contains(ANCHOR_START, StringComparison.Ordinal))
            return text;

        var lines = text.Split('\n');
        return string.Join('\n', lines.Where(line => !TryReadAnchor(line, out _)));
    }

    /// <summary>
    /// Writes the anchor, the title, and the table of the chart, with LF line endings and without a line break at
    /// the end.
    /// </summary>
    /// <param name="chart">A chart whose spec passed <see cref="ChatChartValidator"/>.</param>
    public static string ToMarkdown(ChatChart chart)
    {
        var spec = chart.Spec;
        var builder = new StringBuilder();
        builder.AppendLineLF(Anchor(chart.Id));

        builder.Append("**").Append(Escape(spec.Title)).Append("**");
        if (spec.Subtitle is not null)
            builder.Append(" · ").Append(Escape(spec.Subtitle));

        builder.AppendLineLF();
        builder.AppendLineLF();

        //
        // The header: the name of the x axis, then one column per series, with the unit of the values:
        //
        builder.Append("| ").Append(Escape(spec.XLabel ?? string.Empty)).Append(" |");
        foreach (var series in spec.Series)
        {
            builder.Append(' ').Append(Escape(series.Name));
            if (spec.Unit is not null)
                builder.Append(" (").Append(Escape(spec.Unit)).Append(')');

            builder.Append(" |");
        }

        builder.AppendLineLF();
        builder.Append("|---|");
        foreach (var _ in spec.Series)
            builder.Append("---:|");

        //
        // One row per entry of the x axis:
        //
        var entries = spec.XAxis is ChatChartAxis.TIME ? ChatChartTimeFormat.ForTheTable(spec.X) : spec.X;
        for (var row = 0; row < spec.X.Count; row++)
        {
            builder.AppendLineLF();
            builder.Append("| ").Append(Escape(entries[row])).Append(" |");
            foreach (var series in spec.Series)
                builder.Append(' ').Append(FormatValue(series.Data[row])).Append(" |");
        }

        return builder.ToString();
    }

    /// <summary>
    /// Writes a value with a period, so that the model in a later message, a CSV export, and every reader get the
    /// same number regardless of the language of the app.
    /// </summary>
    /// <remarks>
    /// The table is the canonical data of the chart: copies, exports, CSV files, and the model in a later
    /// message read it. The value is therefore written so that it reads back as the same double, with the
    /// fewest digits which do that, and never rounded for display. Without an exponent where that stays
    /// readable; a tiny or huge value, e.g., of a physical constant, keeps its exponent instead of turning into
    /// a long row of zeros.
    /// </remarks>
    public static string FormatValue(double value)
    {
        var roundTrip = value.ToString("R", CultureInfo.InvariantCulture);
        var magnitude = Math.Abs(value);
        return magnitude is 0 or < 1e-6 or >= 1e15 || !roundTrip.Contains('E')
            ? roundTrip
            : WithoutExponent(roundTrip);
    }

    /// <summary>
    /// Writes a number of the form 1.25E-05 without its exponent, as 0.0000125, keeping every digit.
    /// </summary>
    private static string WithoutExponent(string number)
    {
        var exponentIndex = number.IndexOf('E');
        var exponent = int.Parse(number[(exponentIndex + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var mantissa = number[..exponentIndex];
        var sign = mantissa.StartsWith('-') ? "-" : string.Empty;
        mantissa = mantissa.TrimStart('-');

        var pointIndex = mantissa.IndexOf('.');
        var digits = mantissa.Replace(".", string.Empty, StringComparison.Ordinal);
        var newPointIndex = (pointIndex < 0 ? mantissa.Length : pointIndex) + exponent;

        if (newPointIndex <= 0)
            return $"{sign}0.{new string('0', -newPointIndex)}{digits}";

        if (newPointIndex >= digits.Length)
            return $"{sign}{digits}{new string('0', newPointIndex - digits.Length)}";

        return $"{sign}{digits[..newPointIndex]}.{digits[newPointIndex..]}";
    }

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (MARKDOWN_CHARACTERS.Contains(character))
                builder.Append('\\');

            builder.Append(character);
        }

        return builder.ToString();
    }
}