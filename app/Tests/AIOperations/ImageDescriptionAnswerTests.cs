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
            {"description": " A bicycle stand. ", "objects": [{"name": "bicycle", "count": "about 40", "details": "mostly black"}], "text": "Straße 12\nZażółć gęślą jaźń\n駐輪場", "answer": "Yes, one is red."}
            ```
            """, hasQuestion: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            Assert.That(result.ImageError, Is.EqualTo(ModelImageErrorCode.NONE));
            Assert.That(result.Image!.Description, Is.EqualTo("A bicycle stand."));
            Assert.That(result.Image.Objects, Is.EqualTo(new[] { new DescribedObject { Name = "bicycle", Count = "about 40", Details = "mostly black" } }));
            Assert.That(result.Image.Text, Is.EqualTo("Straße 12\nZażółć gęślą jaźń\n駐輪場"));
            Assert.That(result.Image.Answer, Is.EqualTo("Yes, one is red."));
        }
    }

    /// <summary>
    /// Checks that a number without quotes stays readable, which models write for a count or for an image of a number.
    /// </summary>
    [Test]
    public void NumbersWithoutQuotesAreRead()
    {
        var result = ImageDescriptionOperation.ReadAnswer("""{"description": "A house number.", "objects": [{"name": "sign", "count": 1}], "text": 42, "answer": 42}""", hasQuestion: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            Assert.That(result.Image!.Objects.Single(), Is.EqualTo(new DescribedObject { Name = "sign", Count = "1" }));
            Assert.That(result.Image.Text, Is.EqualTo("42"));
            Assert.That(result.Image.Answer, Is.EqualTo("42"));
        }
    }

    [Test]
    public void AnImageWithoutTextAndObjectsIsAnswered()
    {
        var result = ImageDescriptionOperation.ReadAnswer("""{"description": "An empty white page.", "objects": [], "text": null, "answer": ""}""", hasQuestion: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            Assert.That(result.Image!.Objects, Is.Empty);
            Assert.That(result.Image.Text, Is.Empty);
            Assert.That(result.Image.Answer, Is.Empty);
        }
    }

    [Test]
    public void WithoutAQuestionNothingCountsAsItsAnswer()
    {
        var result = ImageDescriptionOperation.ReadAnswer("""{"description": "A cat.", "objects": [], "text": "", "answer": "There was no question."}""", hasQuestion: false);

        Assert.That(result.Image?.Answer, Is.Empty);
    }

    [TestCase("I cannot see an image.", TestName = "NoJson")]
    [TestCase("""{"description": "A cat.", "objects": [], "text": "", "answer": """, TestName = "BrokenOffJson")]
    [TestCase("""{"error": "The image could not be processed."}""", TestName = "AnErrorAsJson")]
    [TestCase("""{"description": " ", "objects": [], "text": "", "answer": "Yes."}""", TestName = "AnEmptyDescription")]
    [TestCase("""{"description": "A cat.", "text": "", "answer": "Yes."}""", TestName = "NoListOfObjects")]
    [TestCase("""{"description": "A cat.", "objects": [null], "text": "", "answer": "Yes."}""", TestName = "NullInsteadOfAnObject")]
    [TestCase("""{"description": "A cat.", "objects": [{"count": "1"}], "text": "", "answer": "Yes."}""", TestName = "AnObjectWithoutAName")]
    [TestCase("""{"description": "A cat.", "objects": [], "text": "", "answer": ""}""", TestName = "NoAnswerToTheQuestion")]
    public void AnUnusableAnswerDescribesNothing(string answer)
    {
        var result = ImageDescriptionOperation.ReadAnswer(answer, hasQuestion: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Image, Is.Null);
            Assert.That(result.Reason, Is.Not.Empty);
        }
    }

    [Test]
    public void TheQuestionReachesTheModel()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageDescriptionOperation.UserPromptOf(" Is one of them red? "), Does.EndWith("Is one of them red?"));
            Assert.That(ImageDescriptionOperation.UserPromptOf("  "), Is.EqualTo("Describe the attached image."));
        }
    }
}