using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Says that a solution holds for each root of a polynomial.
/// </summary>
/// <param name="Unknown">The unknown which is the root. The values of all others may contain it.</param>
/// <param name="Polynomial">The polynomial of this unknown.</param>
/// <param name="Numbers">For each root, the numbers of all unknowns in their order. None at all when there is no formula for the roots, or with given variables.</param>
public sealed record SystemRoots(Entity.Variable Unknown, Entity Polynomial, IReadOnlyList<IReadOnlyList<Entity.Number.Complex>> Numbers);