using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// The classes of integers for each of which a function has a single value: cos(2 * pi * n / 3) has one for n = 3 * m, another one for n = 3 * m + 1, and so on.
/// </summary>
/// <param name="Variable">The index of the family.</param>
/// <param name="Count">The number of classes.</param>
public sealed record IndexClasses(Entity.Variable Variable, int Count);