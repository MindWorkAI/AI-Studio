using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// A term of a sum, whose minus sign is kept apart.
/// </summary>
/// <param name="Expression">The term without the minus sign.</param>
/// <param name="IsNegative">Whether the term is subtracted.</param>
public sealed record WrittenTerm(Entity Expression, bool IsNegative);