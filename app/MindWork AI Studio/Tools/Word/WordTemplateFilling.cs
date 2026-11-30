using System.Globalization;

using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.Word;

/// <summary>
/// What an export needs to fill a Word template besides its content.
/// </summary>
/// <param name="Plan">What goes where, as the check of the answer of the AI task made it.</param>
/// <param name="Fingerprints">The fingerprints of the slots of the template which the analysis read; when the file shows others, the plan no longer fits it.</param>
/// <param name="UnfilledFields">What becomes of the slots which stay unfilled.</param>
/// <param name="Culture">The culture of the language of the template, for dates of places which state no language of their own.</param>
public sealed record WordTemplateFilling(WordFillPlan Plan, IReadOnlyDictionary<string, string> Fingerprints, UnfilledFieldsBehavior UnfilledFields, CultureInfo Culture);