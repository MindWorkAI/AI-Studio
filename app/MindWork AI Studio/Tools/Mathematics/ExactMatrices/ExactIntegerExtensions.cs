using System.Numerics;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Converts between the integers of .NET, with which the exact arithmetic computes, and those of AngouriMath.
/// </summary>
/// <remarks>
/// With 50 to 500 digits, the integers of .NET are 3 to 17 times as fast. Both have the same bytes, so no digits are written
/// and read for a conversion.
/// </remarks>
public static class ExactIntegerExtensions
{
    extension(BigInteger value)
    {
        /// <summary>
        /// Converts the integer to one of AngouriMath.
        /// </summary>
        /// <returns>The same integer.</returns>
        public EInteger ToEInteger() => EInteger.FromBytes(value.ToByteArray(), littleEndian: true);
    }

    extension(EInteger value)
    {
        /// <summary>
        /// Converts the integer to one of .NET.
        /// </summary>
        /// <returns>The same integer.</returns>
        public BigInteger ToBigInteger() => new(value.ToBytes(littleEndian: true));
    }
}