using System.Globalization;

using AIStudio.Tools.Mathematics.Finance;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks when regular payments are due.
/// </summary>
[TestFixture]
public sealed class PaymentRhythmTests
{
    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static PaymentRhythm RhythmOf(int periodsPerYear) => PaymentRhythm.TryOf(periodsPerYear, out var rhythm) ? rhythm : throw new AssertionException($"{periodsPerYear} payments per year have no rhythm.");

    [TestCase(1, "2027-01-31", "2028-01-31", "2029-01-31")]
    [TestCase(2, "2027-08-31", "2028-02-29", "2028-08-31")]
    [TestCase(3, "2027-01-01", "2027-05-01", "2027-09-01")]
    [TestCase(4, "2027-11-30", "2028-02-29", "2028-05-30")]
    [TestCase(6, "2027-12-15", "2028-02-15", "2028-04-15")]
    [TestCase(12, "2027-01-31", "2027-02-28", "2027-03-31", Description = "A short month moves no later payment.")]
    [TestCase(13, "2027-01-01", "2027-01-29", "2027-02-26")]
    [TestCase(26, "2027-01-01", "2027-01-15", "2027-01-29")]
    [TestCase(52, "2027-12-28", "2028-01-04", "2028-01-11")]
    public void EveryPaymentIsCountedFromTheFirstOne(int periodsPerYear, string first, string second, string third)
    {
        var rhythm = RhythmOf(periodsPerYear);
        Assert.That(Enumerable.Range(0, 3).Select(index => rhythm.DateOf(Date(first), index)), Is.EqualTo(new[] { Date(first), Date(second), Date(third) }));
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(5)]
    [TestCase(24)]
    [TestCase(365)]
    public void WithoutWholeMonthsOrWeeksThereIsNoRhythm(int periodsPerYear) => Assert.That(PaymentRhythm.TryOf(periodsPerYear, out _), Is.False);

    [Test]
    public void EveryKnownNumberHasARhythm() => Assert.That(PaymentRhythm.KnownPeriodsPerYear, Has.All.Matches<int>(periodsPerYear => PaymentRhythm.TryOf(periodsPerYear, out _)));
}