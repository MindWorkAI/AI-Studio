using System.Text.Json;

namespace AIStudio.Provider;

/// <summary>
/// Reads the numbers a provider reports next to its answer, one by one.
/// </summary>
/// <remarks>
/// The line which carries them may carry text or the end of the answer as well. Were the numbers typed, a single one in an
/// unexpected shape would make the whole line unreadable. Read this way, it costs nothing but itself.
/// </remarks>
internal static class ReportedNumberExtensions
{
    /// <param name="element">What the provider sent, or null when it sent nothing.</param>
    extension(JsonElement? element)
    {
        /// <summary>
        /// Finds a property of an object.
        /// </summary>
        /// <param name="name">The name of the property, as the provider writes it.</param>
        /// <returns>The value, or null when there is no such object or no such property.</returns>
        public JsonElement? Find(string name) => element is { ValueKind: JsonValueKind.Object } parent && parent.TryGetProperty(name, out var value) ? value : null;

        /// <summary>
        /// Reads a number of tokens.
        /// </summary>
        /// <returns>The number, or null when it is none or below 0.</returns>
        public int? ReadTokens() => element is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var tokens) && tokens >= 0 ? tokens : null;

        /// <summary>
        /// Reads a number of milliseconds.
        /// </summary>
        /// <returns>The time, or null when it is none, below 0, or longer than any time.</returns>
        public TimeSpan? ReadMilliseconds() => element is { ValueKind: JsonValueKind.Number } number && number.TryGetDouble(out var milliseconds) && milliseconds >= 0 && milliseconds < TimeSpan.MaxValue.TotalMilliseconds
            ? TimeSpan.FromMilliseconds(milliseconds)
            : null;
    }
}