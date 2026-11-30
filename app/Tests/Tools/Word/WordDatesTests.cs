using System.Globalization;

using AIStudio.Tools.Word;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks how an export writes a date into a Word template whose place states no format of its own.
/// </summary>
[TestFixture]
public sealed class WordDatesTests
{
    [TestCase("dddd, d. MMMM yyyy", "d. MMMM yyyy", TestName = "German")]
    [TestCase("dddd, MMMM d, yyyy", "MMMM d, yyyy", TestName = "US English")]
    [TestCase("dddd d MMMM yyyy", "d MMMM yyyy", TestName = "French")]
    [TestCase("dddd, d 'de' MMMM 'de' yyyy", "d 'de' MMMM 'de' yyyy", TestName = "Spanish, with quoted text")]
    [TestCase("yyyy'年'M'月'd'日'dddd", "yyyy'年'M'月'd'日'", TestName = "Japanese, with the weekday at the end")]
    [TestCase("d MMMM yyyy, dddd", "d MMMM yyyy", TestName = "The weekday after a comma")]
    [TestCase("d MMMM yyyy", "d MMMM yyyy", TestName = "No weekday")]
    [TestCase("'dddd' d MMMM", "'dddd' d MMMM", TestName = "A quoted text which looks like a weekday")]
    [TestCase("ddddd d MMMM", "ddddd d MMMM", TestName = "A run of d longer than a weekday")]
    public void TheWeekdayLeavesThePattern(string pattern, string expected)
    {
        Assert.That(WordDates.WithoutWeekday(pattern), Is.EqualTo(expected));
    }

    [TestCase("de-DE", "30. November 2026")]
    [TestCase("en-US", "November 30, 2026")]
    public void ADateIsWrittenInFullWithoutItsWeekday(string culture, string expected)
    {
        Assert.That(WordDates.LongDateOf(new DateOnly(2026, 11, 30), CultureInfo.GetCultureInfo(culture)), Is.EqualTo(expected));
    }
}