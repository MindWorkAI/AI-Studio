using System.Globalization;

using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks which number formats a table takes, and what becomes of a number with one.
/// </summary>
[TestFixture]
public sealed class TableNumberFormatTests
{
    [TestCase("0", "0")]
    [TestCase(" 0.00 ", "0.00")]
    [TestCase("#,##0", "#,##0")]
    [TestCase("#,##0.0000000000", "#,##0.0000000000")]
    [TestCase("0.0%", "0.0%")]
    [TestCase("#,##0%", "#,##0%")]
    [TestCase("0.00E+00", "0.00E+00")]
    [TestCase("#,##0.00 €", "#,##0.00\" €\"")]
    [TestCase("#,##0.00\u00A0€", "#,##0.00\"\u00A0€\"", Description = "A space which keeps both parts on one line.")]
    [TestCase("#,##0.00 \"€\"", "#,##0.00\" €\"")]
    [TestCase("$#,##0.00", "\"$\"#,##0.00")]
    [TestCase("¥ 0", "\"¥ \"0")]
    [TestCase("\"CHF\" #,##0.00", "\"CHF \"#,##0.00")]
    [TestCase("0.00\"SEK\"", "0.00\"SEK\"")]
    public void AKnownFormatIsWrittenTheWayExcelReadsIt(string text, string expectedCode)
    {
        var isKnown = TableNumberFormat.TryRead(text, out var format);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isKnown, Is.True);
            Assert.That(format?.Code, Is.EqualTo(expectedCode));
        }
    }

    [TestCase("")]
    [TestCase("General")]
    [TestCase("@")]
    [TestCase("#")]
    [TestCase("00")]
    [TestCase("0.")]
    [TestCase("0.0#")]
    [TestCase("0.00000000000", Description = "More than ten decimals.")]
    [TestCase("0,00")]
    [TestCase("#.##0,00 €", Description = "The German notation.")]
    [TestCase("#,##0.00 CHF", Description = "Excel takes H for the hour.")]
    [TestCase("#,##0.00 \"chf\"")]
    [TestCase("#,##0.00 \"km/h\"")]
    [TestCase("#,##0.00 €/m²")]
    [TestCase("€ #,##0.00 €")]
    [TestCase("$0.0%")]
    [TestCase("0.0% €")]
    [TestCase("#,##0.00E+00")]
    [TestCase("0.00E-00")]
    [TestCase("0.00;[Red]-0.00")]
    [TestCase("[>100]0")]
    [TestCase("yyyy-mm-dd")]
    [TestCase("0\n0")]
    [TestCase("0\"&A1")]
    public void AnyOtherFormatIsUnknown(string text) => Assert.That(TableNumberFormat.TryRead(text, out _), Is.False);

    [TestCase("0", 2.5, "3")]
    [TestCase("0", -0.4, "0", Description = "No spreadsheet shows a negative zero.")]
    [TestCase("0.00", 1.005, "1.01", Description = "As Excel does, although the double is a little smaller.")]
    [TestCase("0.00", 0.1 + 0.2, "0.30")]
    [TestCase("#,##0.00 €", 1234567.891, "1234567.89")]
    [TestCase("$#,##0.00", -7616.695, "-7616.70")]
    [TestCase("0.0%", 0.03456, "0.035", Description = "3.5% has three decimals once it is a plain number.")]
    [TestCase("0%", -0.125, "-0.13")]
    [TestCase("0.00E+00", 6.62607015E-34, "6.62607015E-34", Description = "How many decimals that has depends on the number.")]
    [TestCase("0.00", 1.5E300, "1.5E+300")]
    [TestCase("0.00", 1E-30, "0.00")]
    public void AComputedNumberIsRoundedToTheDecimalsOfItsFormat(string text, double number, string expected) => Assert.That(FormatOf(text).Round(number), Is.EqualTo(expected));

    [TestCase("#,##0.00 €", "1234567.891", "1,234,567.89 €")]
    [TestCase("\"CHF\" 0", "-5", "-CHF 5")]
    [TestCase("$#,##0.00", "-0.001", "$0.00", Description = "No spreadsheet shows a negative zero.")]
    [TestCase("#,##0.00 €", "1.005", "1.01 €")]
    [TestCase("0.0%", "0.035", "3.5%")]
    [TestCase("0.00E+00", "299792458", "3.00E+08")]
    [TestCase("0.00E+00", "-1e-320", "-1.00E-320")]
    [TestCase("#,##0.00 €", "999999999999999.99", "999,999,999,999,999.99 €", Description = "More digits than a double has.")]
    public void ANumberIsShownAsInASpreadsheet(string text, string number, string expected) => Assert.That(FormatOf(text).Show(number, CultureInfo.InvariantCulture), Is.EqualTo(expected));

    [TestCase("#,##0.00 €", "-1234567.891", "-1.234.567,89 €")]
    [TestCase("0.0%", "0.035", "3,5%")]
    [TestCase("0.00E+00", "299792458", "3,00E+08")]
    public void ANumberHasTheSeparatorsOfTheLanguage(string text, string number, string expected) => Assert.That(FormatOf(text).Show(number, CultureInfo.GetCultureInfo("de-DE")), Is.EqualTo(expected));

    [TestCase("damaged")]
    [TestCase("")]
    [TestCase("NaN")]
    public void WhatIsNoNumberIsNotShown(string number) => Assert.That(FormatOf("#,##0.00 €").Show(number, CultureInfo.InvariantCulture), Is.Null);

    /// <summary>
    /// A file keeps the format as this text, so what comes back has to be the same format.
    /// </summary>
    [TestCase("0")]
    [TestCase("#,##0.0000000000")]
    [TestCase("#,##0%")]
    [TestCase("0.00E+00")]
    [TestCase("#,##0.00 €")]
    [TestCase("#,##0.00\u00A0€")]
    [TestCase("$#,##0.00")]
    [TestCase("¥ 0")]
    [TestCase("\"CHF\" #,##0.00")]
    [TestCase("0.00\"SEK\"")]
    [TestCase("#,##0.00 \"PLN\"")]
    public void TheTextOfAFormatIsReadAgain(string text)
    {
        var format = FormatOf(text);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(format.Text, Is.EqualTo(text));
            Assert.That(FormatOf(format.Text), Is.EqualTo(format));
        }
    }

    [Test]
    public void TheSameFormatIsEqual()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FormatOf("0.00 €"), Is.EqualTo(FormatOf(" 0.00 \"€\" ")));
            Assert.That(FormatOf("0.00 €"), Is.Not.EqualTo(FormatOf("0.00€")));
        }
    }

    private static TableNumberFormat FormatOf(string text) => TableNumberFormat.TryRead(text, out var format) ? format : throw new AssertionException($"The format '{text}' is unknown.");
}