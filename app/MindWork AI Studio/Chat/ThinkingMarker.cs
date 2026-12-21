namespace AIStudio.Chat;

/// <summary>
/// A pair of markers between which a model writes its thinking into the text of its answer.
/// </summary>
/// <param name="Open">The marker which starts the thinking.</param>
/// <param name="Close">The marker which ends the thinking; the answer follows right behind it.</param>
/// <param name="AnswerEnds">The tokens with which this kind of model ends its answer, which a server may leave in the text; empty for most kinds.</param>
public sealed record ThinkingMarker(string Open, string Close, IReadOnlyList<string> AnswerEnds);