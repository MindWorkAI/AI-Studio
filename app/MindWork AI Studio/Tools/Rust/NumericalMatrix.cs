namespace AIStudio.Tools.Rust;

/// <summary>
/// A matrix of floating-point numbers, as the app and the runtime exchange it.
/// </summary>
/// <param name="Rows">The number of rows.</param>
/// <param name="Columns">The number of columns.</param>
/// <param name="Real">The real parts of all entries, row by row.</param>
/// <param name="Imaginary">Their imaginary parts, or null when all entries are real.</param>
/// <param name="RelativeError">Only for a matrix the app sends: the share of itself by which each entry may be off, in addition to its rounding to a floating-point number.</param>
/// <param name="AbsoluteError">Only for a matrix the app sends: by how much each entry may be off as well.</param>
public sealed record NumericalMatrix(int Rows, int Columns, IReadOnlyList<double> Real, IReadOnlyList<double>? Imaginary = null, double RelativeError = 0, double AbsoluteError = 0);