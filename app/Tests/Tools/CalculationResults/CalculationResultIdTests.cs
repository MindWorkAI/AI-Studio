using AIStudio.Tools.CalculationResults;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks which texts count as the ID of a calculation result, since an ID leads to a file.
/// </summary>
[TestFixture]
public sealed class CalculationResultIdTests
{
    [TestCase("r1", 1UL)]
    [TestCase("r42", 42UL)]
    [TestCase("r18446744073709551615", ulong.MaxValue)]
    public void AnIdHoldsItsNumber(string id, ulong expected)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(CalculationResultId.TryGetNumber(id, out var number), Is.True);
            Assert.That(number, Is.EqualTo(expected));
            Assert.That(CalculationResultId.Of(number), Is.EqualTo(id));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("r")]
    [TestCase("1")]
    [TestCase("R1")]
    [TestCase("r0")]
    [TestCase("r01")]
    [TestCase("r-1")]
    [TestCase("r+1")]
    [TestCase("r1 ")]
    [TestCase(" r1")]
    [TestCase("r1.5")]
    [TestCase("r1,000")]
    [TestCase("r1/../../settings")]
    [TestCase("../r1")]
    [TestCase("r١")]
    [TestCase("r1١")]
    [TestCase("r18446744073709551616")]
    public void EverythingElseIsNoId(string? text) => Assert.That(CalculationResultId.TryGetNumber(text, out _), Is.False);
}