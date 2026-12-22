using AIStudio.AIOperations.ImageDescription;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which answers of a model count as the description of an image.
/// </summary>
/// <remarks>
/// The description is all the model of a chat ever learns about the image, so an answer which holds none must not pass
/// for an image which shows nothing.
/// </remarks>
[TestFixture]
public sealed class ImageDescriptionAnswerTests
{
    [Test]
    public void ACompleteAnswerIsReadAsItIs()
    {
        var result = ImageDescriptionOperation.ReadAnswer(
            """
            Here is the description:

            ```json
            {"description": " A bicycle stand. ", "objects": [{"name": "bicycle", "count": "about 40", "details": "mostly black"}], "text": "Straße 12\nZażółć gęślą jaźń\n駐輪場"}
            ```
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            Assert.That(result.ImageError, Is.EqualTo(ModelImageErrorCode.NONE));
            Assert.That(result.Image!.Description, Is.EqualTo("A bicycle stand."));
            Assert.That(result.Image.Objects, Is.EqualTo(new[] { new DescribedObject { Name = "bicycle", Count = "about 40", Details = "mostly black" } }));
            Assert.That(result.Image.Text, Is.EqualTo("Straße 12\nZażółć gęślą jaźń\n駐輪場"));
        }
    }

    /// <summary>
    /// Checks that a number without quotes stays readable, which models write for a count or for an image of a number.
    /// </summary>
    [Test]
    public void NumbersWithoutQuotesAreRead()
    {
        var result = ImageDescriptionOperation.ReadAnswer("""{"description": "A house number.", "objects": [{"name": "sign", "count": 1}], "text": 42}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            Assert.That(result.Image!.Objects.Single(), Is.EqualTo(new DescribedObject { Name = "sign", Count = "1" }));
            Assert.That(result.Image.Text, Is.EqualTo("42"));
        }
    }

    [Test]
    public void AnImageWithoutTextAndObjectsIsAnswered()
    {
        var result = ImageDescriptionOperation.ReadAnswer("""{"description": "An empty white page.", "objects": [], "text": null}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            Assert.That(result.Image!.Objects, Is.Empty);
            Assert.That(result.Image.Text, Is.Empty);
        }
    }

    [TestCase("I cannot see an image.", TestName = "NoJson")]
    [TestCase("""{"description": "A cat.", "objects": [], "text": """, TestName = "BrokenOffJson")]
    [TestCase("""{"error": "The image could not be processed."}""", TestName = "AnErrorAsJson")]
    [TestCase("""{"description": " ", "objects": [], "text": ""}""", TestName = "AnEmptyDescription")]
    [TestCase("""{"description": "A cat.", "text": ""}""", TestName = "NoListOfObjects")]
    [TestCase("""{"description": "A cat.", "objects": [null], "text": ""}""", TestName = "NullInsteadOfAnObject")]
    [TestCase("""{"description": "A cat.", "objects": [{"count": "1"}], "text": ""}""", TestName = "AnObjectWithoutAName")]
    public void AnUnusableAnswerDescribesNothing(string answer)
    {
        var result = ImageDescriptionOperation.ReadAnswer(answer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Image, Is.Null);
            Assert.That(result.Reason, Is.Not.Empty);
        }
    }
}