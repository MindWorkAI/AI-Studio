namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// What an unknown of an ExactRing stands for, which decides how certain it is that a polynomial of it is not 0.
/// </summary>
public enum ExactUnknownKind
{
    /// <summary>
    /// A variable, such as x. A polynomial of variables is 0 for all their values only when no term is left.
    /// </summary>
    VARIABLE,

    /// <summary>
    /// The number pi or e. Neither is a root of a polynomial with integers and roots of them, but nobody knows how the two relate.
    /// </summary>
    TRANSCENDENTAL_NUMBER,

    /// <summary>
    /// Any other number, such as sin(1) or 2^(1/3), which may well be a root of a polynomial.
    /// </summary>
    NUMBER,

    /// <summary>
    /// A formula with variables, such as sin(t) or sqrt(t), which may be related to others.
    /// </summary>
    FUNCTION,
}