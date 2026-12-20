using System.Globalization;

using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.Word;

/// <summary>
/// What an export needs to fill the placeholders of a Word template without the AI task, also when the content takes the
/// place of its body, see WordPlaceholderFallback.
/// </summary>
/// <param name="UnfilledFields">What becomes of the placeholders which stay unfilled.</param>
/// <param name="Culture">The culture of the user, for the date of a template which states no language.</param>
/// <param name="Today">The date of today.</param>
public sealed record WordPlaceholderFallbackOptions(UnfilledFieldsBehavior UnfilledFields, CultureInfo Culture, DateOnly Today);