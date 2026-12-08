using System.Globalization;

using AIStudio.Tools.Word;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks that the numbers of a Word document do not depend on the region settings of the computer.
/// </summary>
/// <remarks>
/// A document keeps its numbers as text, e.g., the indentation of a paragraph, which is negative when the paragraph
/// reaches into the left margin. Word reads only the minus sign of ASCII. All cases run under sv-SE, which writes a
/// negative number with the minus sign of Unicode, U+2212.
/// </remarks>
[TestFixture]
[SetCulture("sv-SE")]
public sealed class WordNumbersTests
{
    [Test]
    public void TheCultureWritesAnotherMinusSign()
    {
        Assert.That((-360).ToString(CultureInfo.CurrentCulture), Is.Not.EqualTo("-360"), "Without another minus sign, the other cases check nothing.");
    }

    [Test]
    public void ANegativeNumberGetsTheMinusSignWordReads()
    {
        Assert.That(WordNumbers.Write(-360), Is.EqualTo("-360"));
    }

    [Test]
    public void ANegativeNumberOfTheDocumentIsRead()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WordNumbers.Read("-360"), Is.EqualTo(-360));
            Assert.That(WordNumbers.TryRead("-360", out var number), Is.True);
            Assert.That(number, Is.EqualTo(-360));
        }
    }

    [Test]
    public void ATextWithoutANumberHoldsNone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WordNumbers.Read(null), Is.Null);
            Assert.That(WordNumbers.Read("auto"), Is.Null);
        }
    }
}