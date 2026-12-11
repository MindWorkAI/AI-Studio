namespace AIStudio.Provider.GWDG;

/// <summary>
/// One model as SAIA lists it.
/// </summary>
/// <remarks>
/// SAIA states a name to show for each model, under <c>name</c>, where the shared OpenAI-compatible
/// record expects <c>display_name</c>. It states no context window: the windows are only in a table
/// of the Chat AI documentation, rounded and meant for people. The kinds of input and output it
/// names, <c>input</c> and <c>output</c>, stay unread for now, because a model list can only state a
/// window to the app so far.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="Name">The name SAIA shows for the model, where it says.</param>
public readonly record struct GWDGModel(string Id, string? Name);