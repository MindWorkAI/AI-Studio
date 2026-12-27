namespace AIStudio.Provider.OpenAI;

/// <summary>
/// An item of the conversation which brings the model further tools.
/// </summary>
/// <remarks>
/// The tools are available from this item on, so it has to stand at the same place in every later request. The
/// documentation allows no other role than the one of the developer.
/// </remarks>
public sealed record ResponsesAdditionalToolsItem
{
    public string Type { get; set; } = "additional_tools";

    public string Role { get; set; } = "developer";

    public IList<object> Tools { get; set; } = [];
}