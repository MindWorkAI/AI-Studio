using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// A point at which two expressions have different values.
/// </summary>
/// <param name="Point">The exact value of each variable; empty for expressions without variables.</param>
/// <param name="Left">The value of the left expression there.</param>
/// <param name="Right">The value of the right expression there.</param>
public sealed record IdentityCounterexample(IReadOnlyDictionary<Entity.Variable, Entity> Point, Entity.Number.Complex Left, Entity.Number.Complex Right);