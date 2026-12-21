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
/// <param name="FileHash">The SHA-256 of the template file which the AI task planned for, as lowercase hexadecimal digits, see FileContentHash; when the file holds another content, the plan no longer fits it, even if no slot changed, e.g., after a paragraph was added before the sample text. Null when the plan comes from the same reading of the file which fills it.</param>
public sealed record WordTemplateFilling(WordFillPlan Plan, IReadOnlyDictionary<string, string> Fingerprints, UnfilledFieldsBehavior UnfilledFields, CultureInfo Culture, string? FileHash = null);