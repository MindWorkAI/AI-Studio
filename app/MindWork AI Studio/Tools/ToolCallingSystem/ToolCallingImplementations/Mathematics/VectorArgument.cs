using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics.NumericalMatrices;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// A vector a model passed: written out, or as the ID of a stored result.
/// </summary>
/// <param name="Entries">The entries as text. Those of a stored result are missing until LinearAlgebraArguments read them from the file.</param>
/// <param name="Stored">The stored result the vector stands for; null for one which the model wrote out.</param>
/// <param name="Origin">What the stored result passes on to everything computed from it; null for a vector which the model wrote out, and until the file was read.</param>
public sealed record VectorArgument(IReadOnlyList<string> Entries, StoredCalculationResult? Stored = null, StoredResultOrigin? Origin = null)
{
    /// <summary>
    /// The entries of a stored result as numbers, once a numerical computation read them from the file; null for everything else.
    /// </summary>
    public NumericalEntries? Numbers { get; init; }

    /// <summary>
    /// How many entries the vector has, also before those of a stored result were read.
    /// </summary>
    public int Length => this.Stored?.RowCount ?? this.Entries.Count;

    /// <summary>
    /// The vector for the user who confirms the call.
    /// </summary>
    public string Description => this.Stored?.Id ?? $"({string.Join(", ", this.Entries)})";
}