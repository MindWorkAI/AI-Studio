using AIStudio.Tools.ToolCallingSystem;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how amounts, counts, and dates are read from the lists which a model passes to the tools for payments.
/// </summary>
[TestFixture]
public sealed class NumberArgumentReaderTests
{
    private const string WHEN_LEFT_OUT = "when nothing repeats";

    /// <summary>
    /// The quotes of some models say the same, and no digit gets lost, as it would in a floating-point number.
    /// </summary>
    [TestCase("""[-10000, 1432.86]""", "-1E+4", "1432.86")]
    [TestCase("""["-10000", " 1432.86 "]""", "-1E+4", "1432.86")]
    [TestCase("""[0.10, 1e3, -0.0]""", "0.1", "1E+3", "0")]
    [TestCase("""[1432.8611111111111111111, 1000000000000000]""", "1432.8611111111111111111", "1E+15")]
    [TestCase("""[]""")]
    public void AmountsKeepTheirDigits(string json, params string[] expected) =>
        Assert.That(NumberArgumentReader.ReadRequiredAmounts(Arguments($$"""{"amounts":{{json}}}"""), "amounts").Select(amount => amount.ToString()), Is.EqualTo(expected));

    [TestCase("""{}""", "Missing required argument 'amounts'. It must be a list of plain numbers, such as [-10000, 1432.86].")]
    [TestCase("""{"amounts":5}""", "Argument 'amounts' must be a list of plain numbers, such as [-10000, 1432.86], but was 5.")]
    [TestCase("""{"amounts":[1,"10,000"]}""", "Every value of argument 'amounts' must be a plain number such as -1432.86, but value 2 was \"10,000\".")]
    [TestCase("""{"amounts":["200 €"]}""", "Every value of argument 'amounts' must be a plain number such as -1432.86, but value 1 was \"200 €\".")]
    [TestCase("""{"amounts":["100/3"]}""", "Every value of argument 'amounts' must be a plain number such as -1432.86, but value 1 was \"100/3\".")]
    [TestCase("""{"amounts":[1e999999999]}""", "Every value of argument 'amounts' must be a plain number such as -1432.86, but value 1 was 1e999999999.")]
    [TestCase("""{"amounts":[1000000000000001]}""", "Value 1 of argument 'amounts' was 1000000000000001, but an amount is at most 10^15 and has at most 30 decimal places.")]
    [TestCase("""{"amounts":[1e-31]}""", "Value 1 of argument 'amounts' was 1e-31, but an amount is at most 10^15 and has at most 30 decimal places.")]
    public void AnythingElseIsNoAmount(string json, string expectedMessage) =>
        Assert.That(() => NumberArgumentReader.ReadRequiredAmounts(Arguments(json), "amounts"), Throws.ArgumentException.With.Message.EqualTo(expectedMessage));

    [TestCase("""{}""", null)]
    [TestCase("""{"amount":null}""", null)]
    [TestCase("""{"amount":-1432.860}""", "-1432.86")]
    [TestCase("""{"amount":"0"}""", "0")]
    public void AnAmountMayBeLeftOut(string json, string? expected) => Assert.That(NumberArgumentReader.ReadOptionalAmount(Arguments(json), "amount", WHEN_LEFT_OUT)?.ToString(), Is.EqualTo(expected));

    [TestCase("""{"amount":"5%"}""", "Argument 'amount' must be a plain number such as -1432.86, but was \"5%\". Leave it out when nothing repeats.")]
    [TestCase("""{"amount":[5]}""", "Argument 'amount' must be a plain number such as -1432.86, but was [5]. Leave it out when nothing repeats.")]
    [TestCase("""{"amount":1e16}""", "Argument 'amount' was 1e16, but an amount is at most 10^15 and has at most 30 decimal places.")]
    public void AnythingElseIsNoSingleAmount(string json, string expectedMessage) =>
        Assert.That(() => NumberArgumentReader.ReadOptionalAmount(Arguments(json), "amount", WHEN_LEFT_OUT), Throws.ArgumentException.With.Message.EqualTo(expectedMessage));

    [TestCase("""{"amount":200000.0}""", "2E+5")]
    [TestCase("""{"amount":" 1432.86 "}""", "1432.86")]
    public void ARequiredAmountKeepsItsDigits(string json, string expected) => Assert.That(NumberArgumentReader.ReadRequiredAmount(Arguments(json), "amount").ToString(), Is.EqualTo(expected));

    [TestCase("""{}""", "Missing required argument 'amount'.")]
    [TestCase("""{"amount":"200,000"}""", "Argument 'amount' must be a plain number such as -1432.86, but was \"200,000\".")]
    [TestCase("""{"amount":1e16}""", "Argument 'amount' was 1e16, but an amount is at most 10^15 and has at most 30 decimal places.")]
    public void ARequiredAmountIsRefusedWithoutAdviceToLeaveItOut(string json, string expectedMessage) =>
        Assert.That(() => NumberArgumentReader.ReadRequiredAmount(Arguments(json), "amount"), Throws.ArgumentException.With.Message.EqualTo(expectedMessage));

    [TestCase("""{}""", null)]
    [TestCase("""{"counts":null}""", null)]
    [TestCase("""{"counts":[]}""", new int[0])]
    [TestCase("""{"counts":[1, 240, "12", 2.0]}""", new[] { 1, 240, 12, 2 })]
    public void CountsAreWholeNumbers(string json, int[]? expected) => Assert.That(NumberArgumentReader.ReadOptionalCounts(Arguments(json), "counts", 1_200, WHEN_LEFT_OUT), Is.EqualTo(expected));

    [TestCase("""{"counts":240}""", "Argument 'counts' must be a list of whole numbers, such as [1, 240], but was 240. Leave it out when nothing repeats.")]
    [TestCase("""{"counts":[1, 0]}""", "Every value of argument 'counts' must be a whole number from 1 to 1200, but value 2 was 0.")]
    [TestCase("""{"counts":[1201]}""", "Every value of argument 'counts' must be a whole number from 1 to 1200, but value 1 was 1201.")]
    [TestCase("""{"counts":[1.5]}""", "Every value of argument 'counts' must be a whole number from 1 to 1200, but value 1 was 1.5.")]
    [TestCase("""{"counts":[1e300]}""", "Every value of argument 'counts' must be a whole number from 1 to 1200, but value 1 was 1e300.")]
    public void AnythingElseIsNoCount(string json, string expectedMessage) =>
        Assert.That(() => NumberArgumentReader.ReadOptionalCounts(Arguments(json), "counts", 1_200, WHEN_LEFT_OUT), Throws.ArgumentException.With.Message.EqualTo(expectedMessage));

    [Test]
    public void DatesStayInTheirOrder() => Assert.That(DatesOf("""{"dates":["2028-02-29", " 2027-01-31 ", "2027-01-31"]}"""), Is.EqualTo(new DateOnly[] { new(2028, 2, 29), new(2027, 1, 31), new(2027, 1, 31) }));

    [TestCase("""{}""")]
    [TestCase("""{"dates":null}""")]
    public void DatesMayBeLeftOut(string json) => Assert.That(DatesOf(json), Is.Null);

    [TestCase("""{"dates":"2027-01-31"}""", "Argument 'dates' must be a list of dates such as [\"2027-01-31\", \"2027-02-28\"], but was \"2027-01-31\". Leave it out when nothing repeats.")]
    [TestCase("""{"dates":["2027-01-31", "31.01.2027"]}""", "Every value of argument 'dates' must be a date such as 2027-01-31, but value 2 was \"31.01.2027\".")]
    [TestCase("""{"dates":["2027-02-29"]}""", "Every value of argument 'dates' must be a date such as 2027-01-31, but value 1 was \"2027-02-29\".")]
    [TestCase("""{"dates":[20270131]}""", "Every value of argument 'dates' must be a date such as 2027-01-31, but value 1 was 20270131.")]
    [TestCase("""{"dates":["0227-01-31"]}""", "Every date of argument 'dates' must lie between 1900 and 2999, but value 1 was \"0227-01-31\".")]
    public void AnythingElseIsNoDate(string json, string expectedMessage) => Assert.That(() => DatesOf(json), Throws.ArgumentException.With.Message.EqualTo(expectedMessage));

    [Test]
    public void ASingleDateIsRead()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(DateOf("""{"date":" 2027-01-31 "}"""), Is.EqualTo(new DateOnly(2027, 1, 31)));
            Assert.That(DateOf("{}"), Is.Null);
            Assert.That(DateOf("""{"date":null}"""), Is.Null);
        }
    }

    [TestCase("""{"date":"31.01.2027"}""", "Argument 'date' must be a date such as 2027-01-31, but was \"31.01.2027\". Leave it out when nothing repeats.")]
    [TestCase("""{"date":20270131}""", "Argument 'date' must be a date such as 2027-01-31, but was 20270131. Leave it out when nothing repeats.")]
    [TestCase("""{"date":"0227-01-31"}""", "Argument 'date' must be a date between 1900 and 2999, but was \"0227-01-31\". Leave it out when nothing repeats.")]
    public void AnythingElseIsNoSingleDate(string json, string expectedMessage) => Assert.That(() => DateOf(json), Throws.ArgumentException.With.Message.EqualTo(expectedMessage));

    private static DateOnly? DateOf(string json) => ToolArgumentReader.ReadOptionalDate(Arguments(json), "date", WHEN_LEFT_OUT);

    private static IReadOnlyList<DateOnly>? DatesOf(string json) => ToolArgumentReader.ReadOptionalDates(Arguments(json), "dates", WHEN_LEFT_OUT);
}