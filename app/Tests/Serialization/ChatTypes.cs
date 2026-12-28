using AIStudio.Tools;

namespace AIStudio.Tests.Serialization;

/// <summary>
/// Collects the types of which a stored chat consists.
/// </summary>
public static class ChatTypes
{
    /// <summary>
    /// Returns every type which System.Text.Json meets while it reads a chat, each of them once.
    /// </summary>
    /// <remarks>
    /// Starts with every root which JsonTestRoots reads with the options of chats, not only with the chat itself,
    /// since the converter of a property hides the types behind it.
    /// </remarks>
    public static IReadOnlyList<Type> Collect() => JsonTestRoots.Stored()
        .Select(testCase => (JsonTestRoot)testCase.Arguments[0]!)
        .Where(root => ReferenceEquals(root.Options, WorkspaceBehaviour.JSON_OPTIONS))
        .SelectMany(root => JsonTypeGraph.Collect(root.Type, root.Options))
        .Distinct()
        .ToList();
}