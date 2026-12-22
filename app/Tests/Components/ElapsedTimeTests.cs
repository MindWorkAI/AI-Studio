using AIStudio.Components;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks how an elapsed time is written: below the progress bar of an assistant, in the thinking line of
/// an answer, and in its details.
/// </summary>
/// <remarks>
/// Each unit comes with its symbol, from the largest one the time reaches down to the seconds, and a unit
/// which is zero is left out. The hours keep counting past a day instead of starting over. A number and its
/// unit are joined by a no-break space, written \u00A0 below.
/// </remarks>
[TestFixture]
public sealed class ElapsedTimeTests
{
    [TestCase(0, ExpectedResult = "0\u00A0s")]
    [TestCase(8, ExpectedResult = "8\u00A0s")]
    [TestCase(59, ExpectedResult = "59\u00A0s")]
    [TestCase(61, ExpectedResult = "1\u00A0min 1\u00A0s")]
    [TestCase(2 * 60, ExpectedResult = "2\u00A0min")]
    [TestCase(59 * 60 + 59, ExpectedResult = "59\u00A0min 59\u00A0s")]
    [TestCase(60 * 60, ExpectedResult = "1\u00A0h")]
    [TestCase(60 * 60 + 4, ExpectedResult = "1\u00A0h 4\u00A0s")]
    [TestCase(25 * 60 * 60 + 3 * 60 + 4, ExpectedResult = "25\u00A0h 3\u00A0min 4\u00A0s")]
    public string ATimeSpanIsWrittenInTheUnitsItReaches(int seconds) => ElapsedTime.Format(TimeSpan.FromSeconds(seconds));

    [Test]
    public void ANegativeTimeSpanCountsAsNone() => Assert.That(ElapsedTime.Format(TimeSpan.FromSeconds(-5)), Is.EqualTo("0\u00A0s"), "A clock which was set back must not show a negative time.");

    [Test]
    public void FractionsOfASecondAreCutOff() => Assert.That(ElapsedTime.Format(TimeSpan.FromMilliseconds(1_999)), Is.EqualTo("1\u00A0s"));
}