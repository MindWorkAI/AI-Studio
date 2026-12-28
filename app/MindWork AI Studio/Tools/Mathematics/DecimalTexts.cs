namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The decimals of a result, as text.
/// </summary>
/// <param name="Texts">One decimal for each value, with ResultDecimals.DIGITS significant digits at most.</param>
/// <param name="RoundedTexts">The same ones with MathLimits.ROUNDED_DIGITS significant digits at most.</param>
/// <param name="Digits">How many significant digits every one of the first ones has for certain.</param>
public sealed record DecimalTexts(IReadOnlyList<string> Texts, IReadOnlyList<string> RoundedTexts, int Digits);