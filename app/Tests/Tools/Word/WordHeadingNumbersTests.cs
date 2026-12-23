using AIStudio.Tools.Word;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks which numbers of headings an answer brings along, so that a template which numbers its headings does not show them twice.
/// </summary>
[TestFixture]
public sealed class WordHeadingNumbersTests
{
    [TestCase("1. Mars", 3)]
    [TestCase("1.2 Mars", 4, Description = "Models often write the numbers of sections without a final period.")]
    [TestCase("1.2. Mars", 5)]
    [TestCase("1.2.3 Mars", 6)]
    [TestCase("1) Mars", 3)]
    [TestCase("12. Mars", 4)]
    [TestCase("IV. Mars", 4)]
    [TestCase("ii) Mars", 4)]
    [TestCase("XLIX. Mars", 6)]
    [TestCase("A. Mars", 3)]
    [TestCase("b) Mars", 3)]
    [TestCase("1.\tMars", 3)]
    [TestCase("1. Mars", 3, Description = "A space which does not break.")]
    [TestCase("1.  Mars", 4, Description = "All spaces after the number go along with it.")]
    [TestCase("١. المريخ", 3, Description = "Arabic-Indic digits.")]
    [TestCase("१. मंगल", 3, Description = "Devanagari digits.")]
    [TestCase("1. ä ß € é ø ş ł ж 日本 한", 3)]
    public void ANumberOfAHeadingIsFound(string text, int expectedLength)
    {
        Assert.That(WordHeadingNumbers.LengthOfLeadingNumber(text), Is.EqualTo(expectedLength));
    }

    [TestCase("Mars")]
    [TestCase("2026 in review", Description = "A number without a period is part of the text.")]
    [TestCase("10 reasons for Mars")]
    [TestCase("2026. A review", Description = "A year is no number of a chapter.")]
    [TestCase("1.Mars", Description = "No space follows the number.")]
    [TestCase("1.", Description = "A heading which is nothing but a number keeps it.")]
    [TestCase("3D printing")]
    [TestCase("Dr. Mars")]
    [TestCase("IIII. Mars", Description = "No roman number.")]
    [TestCase("LC. Mars")]
    [TestCase("Ab. Mars")]
    [TestCase("")]
    public void TextWhichIsNoNumberStays(string text)
    {
        Assert.That(WordHeadingNumbers.LengthOfLeadingNumber(text), Is.Zero);
    }

    [TestCase("## 1. Mars\n\n## 2. Venus", true)]
    [TestCase("## 1. Mars\n\n### 1.1 Orbit\n\n## 2. Venus", true)]
    [TestCase("# Report\n\n## 1. Mars\n\n## 2. Venus", true, Description = "A title without a number does not matter.")]
    [TestCase("## I. Mars\n\n## II. Venus", true)]
    [TestCase("## **1.** Mars\n\n## **2.** Venus", true, Description = "The number may be bold.")]
    [TestCase("## 1. $x$\n\n## 2. $y$", true, Description = "Nothing but a formula follows the number.")]
    [TestCase("## $1.$ Mars\n\n## $2.$ Venus", false, Description = "A number within a formula is part of the formula.")]
    [TestCase("## Mars\n\n## Venus", false)]
    [TestCase("## 10. June\n\nThe kickoff.", false, Description = "A heading which starts with a date, when no heading starts with the first number.")]
    [TestCase("## Mars\n\n## Venus\n\n## 1. Earth", false, Description = "Most headings carry no number.")]
    [TestCase("Close to Earth.", false)]
    public void AnAnswerNumbersItsHeadingsAsAWhole(string markdown, bool expected)
    {
        Assert.That(MarkdownWordConverter.HeadingLevelsOf(markdown).HeadingsCarryNumbers, Is.EqualTo(expected));
    }
}