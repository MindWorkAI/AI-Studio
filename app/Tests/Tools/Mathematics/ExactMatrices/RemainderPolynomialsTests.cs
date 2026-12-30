using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tests.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Checks the numbers whose squares leave a given remainder modulo a prime number.
/// </summary>
[TestFixture]
public sealed class RemainderPolynomialsTests
{
    /// <remarks>
    /// The number of twos in the prime number minus 1 decides how many steps the search takes: 1, 2, 4, and 23 of them.
    /// </remarks>
    [TestCase(2_147_483_647)]
    [TestCase(2_147_483_629)]
    [TestCase(17)]
    [TestCase(998_244_353)]
    public void FindsSquareRoots(long prime)
    {
        var arithmetic = new RemainderPolynomials(prime);
        var squares = 0;
        using (Assert.EnterMultipleScope())
        {
            for (var value = 0L; value < 17; value++)
            {
                if (arithmetic.SquareRootOf(value) is not { } root)
                    continue;

                squares++;
                Assert.That(root * root % prime, Is.EqualTo(value), $"The root of {value}");
            }

            for (var number = 1L; number < 17; number++)
                Assert.That(arithmetic.SquareRootOf(number * number % prime), Is.Not.Null, $"The root of {number}^2");

            Assert.That(squares, Is.InRange(5, 14), "Only about every second number has a root.");
        }
    }

    [TestCase(2_147_483_647, false)]
    [TestCase(2_147_483_629, true)]
    [TestCase(998_244_353, true)]
    public void MinusOneHasARootOnlyForSomePrimeNumbers(long prime, bool expected) => Assert.That(new RemainderPolynomials(prime).SquareRootOf(prime - 1) is not null, Is.EqualTo(expected));
}