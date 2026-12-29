using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// What the index of a family has to be to make a value 0, such as 0 for 2 * pi * n.
/// </summary>
/// <param name="Position">The position of the index in the ring.</param>
/// <param name="Value">The value of the index. It is no integer when the value is 0 for no member of the family.</param>
public sealed record IndexZero(int Position, ExactFraction Value);