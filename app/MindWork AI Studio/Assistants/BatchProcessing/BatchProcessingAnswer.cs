using AIStudio.Chat;

namespace AIStudio.Assistants.BatchProcessing;

/// <summary>
/// The answer of the model to one file of a batch run.
/// </summary>
/// <param name="Text">The text of the answer, without the thoughts of the model.</param>
/// <param name="UsedTools">Which tools the model used to get there, for the log.</param>
/// <param name="Restrictions">What the answer demands of every provider which sees it, e.g., after a tool read something which only some providers may see.</param>
public sealed record BatchProcessingAnswer(string Text, string UsedTools, ChatRestrictions Restrictions);