using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// An expression as a + b * r, where r is a square root, or i.
/// </summary>
/// <param name="Rest">What is added to the multiple of the root. It does not contain the root.</param>
/// <param name="Factor">What the root is multiplied by. It does not contain the root either.</param>
/// <param name="Size">The number of parts of both at most.</param>
public sealed record RootParts(Entity Rest, Entity Factor, double Size);