using System.Globalization;

using AIStudio.Chat.Charts;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks how a chart writes its numbers in the language of the app.
/// </summary>
[TestFixture]
public sealed class ChatChartNumberFormatTests
{
    [TestCase(0, "0", "0")]
    [TestCase(149.6, "149.6", "149,6")]
    [TestCase(-7.25, "-7.25", "-7,25")]
    [TestCase(1960, "1960", "1960")]
    [TestCase(9999.5, "9999.5", "9999,5")]
    [TestCase(10000, "10,000", "10.000")]
    [TestCase(1234567.891, "1,234,567.89", "1.234.567,89")]
    [TestCase(0.1 + 0.2, "0.3", "0,3")]
    [TestCase(3.14159265, "3.14159", "3,14159")]
    [TestCase(29.95468879116452, "29.9547", "29,9547")]
    [TestCase(0.0000125, "0.0000125", "0,0000125")]
    [TestCase(1.602176634e-19, "1.60218E-19", "1,60218E-19")]
    [TestCase(6.02214076e23, "6.02214E23", "6,02214E23")]
    public void ANumberFollowsTheLanguageOfTheApp(double value, string english, string german)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatChartNumberFormat.Display(value, CultureInfo.GetCultureInfo("en-US")), Is.EqualTo(english));
            Assert.That(ChatChartNumberFormat.Display(value, CultureInfo.GetCultureInfo("de-DE")), Is.EqualTo(german));
        }
    }

    [TestCase(double.MaxValue)]
    [TestCase(double.Epsilon)]
    [TestCase(-double.MaxValue)]
    public void EveryFiniteNumberCanBeWritten(double value)
    {
        Assert.That(ChatChartNumberFormat.Display(value, CultureInfo.InvariantCulture), Does.Contain('E').And.Length.LessThan(20));
    }

    [TestCase(0.255, "25.5%", "25,5%")]
    [TestCase(1, "100.0%", "100,0%")]
    [TestCase(1d / 3, "33.3%", "33,3%")]
    public void AShareIsWrittenAsAPercentage(double share, string english, string german)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WithoutSpace(ChatChartNumberFormat.DisplayPercentage(share, CultureInfo.GetCultureInfo("en-US"))), Is.EqualTo(english));
            Assert.That(WithoutSpace(ChatChartNumberFormat.DisplayPercentage(share, CultureInfo.GetCultureInfo("de-DE"))), Is.EqualTo(german));
        }
    }

    /// <summary>
    /// The space before the percent sign, and its kind, depend on the version of the language data of the system.
    /// </summary>
    private static string WithoutSpace(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}