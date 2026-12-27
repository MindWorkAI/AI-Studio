using AIStudio.Tools.CalculationResults;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// A vector a model passed: written out, or as the ID of a stored result.
/// </summary>
/// <param name="Entries">The entries as text. Those of a stored result are missing until LinearAlgebraTool read them from the file.</param>
/// <param name="Stored">The stored result the vector stands for; null for one which the model wrote out.</param>
/// <param name="Condition">Where the stored result holds; null when it holds everywhere, or when nothing is known about it.</param>
public sealed record VectorArgument(IReadOnlyList<string> Entries, StoredCalculationResult? Stored = null, string? Condition = null)
{
    /// <summary>
    /// How many entries the vector has, also before those of a stored result were read.
    /// </summary>
    public int Length => this.Stored?.RowCount ?? this.Entries.Count;

    /// <summary>
    /// The vector for the user who confirms the call.
    /// </summary>
    public string Description => this.Stored?.Id ?? $"({string.Join(", ", this.Entries)})";
}