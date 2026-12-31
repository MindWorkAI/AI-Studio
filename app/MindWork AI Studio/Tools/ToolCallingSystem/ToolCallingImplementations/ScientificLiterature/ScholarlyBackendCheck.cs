namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// What a database asks to find out whether one of its parts can be reached, see ScholarlyBackendTest.
/// </summary>
/// <param name="Part">The part.</param>
/// <param name="Server">The host name of the server which answers for it.</param>
/// <param name="AskAsync">
/// Sends one fixed request, never anything of the user, on the same way as the tools do. It ends once the server answered as
/// expected, and throws a ScholarlyDatabaseException otherwise. An answer from the memory would prove nothing.
/// </param>
internal sealed record ScholarlyBackendCheck(ToolBackendPart Part, string Server, Func<CancellationToken, Task> AskAsync);