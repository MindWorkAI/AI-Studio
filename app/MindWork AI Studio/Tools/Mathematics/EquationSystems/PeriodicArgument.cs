using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// The argument of a function which repeats itself, such as that of sin(x) or e^x.
/// </summary>
/// <param name="Argument">The argument. For a power such as 2^x, it is x * ln(2), since 2^x = e^(x * ln(2)).</param>
/// <param name="Period">The period as a multiple of pi, or of i * pi.</param>
/// <param name="Roots">ExactTerm.IMAGINARY_UNIT when the period is a multiple of i * pi, otherwise 0.</param>
public sealed record PeriodicArgument(Entity Argument, int Period, ulong Roots);