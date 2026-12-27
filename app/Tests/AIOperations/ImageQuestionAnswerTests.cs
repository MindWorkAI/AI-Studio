using AIStudio.AIOperations.ImageQuestion;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which answers of a model count as the answer to a question about an image.
/// </summary>
[TestFixture]
public sealed class ImageQuestionAnswerTests
{
    [TestCase("""{"answer": " Zażółć gęślą jaźń, 駐輪場. "}""", "Zażółć gęślą jaźń, 駐輪場.")]
    [TestCase("""{"answer": 42}""", "42")]
    [TestCase("""
              Here is the answer:

              ```json
              {"answer": "Straße 12\nParken verboten"}
              ```
              """, "Straße 12\nParken verboten")]
    public void AnAnswerIsReadAsItIs(string answer, string expected)
    {
        var result = ImageQuestionOperation.ReadAnswer(answer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.True, result.Reason);
            Assert.That(result.ImageError, Is.EqualTo(ModelImageErrorCode.NONE));
            Assert.That(result.Answer, Is.EqualTo(expected));
        }
    }

    [TestCase("I cannot see an image.", TestName = "TextInsteadOfJson")]
    [TestCase("""{"answer": """, TestName = "BrokenOffAnswer")]
    [TestCase("""{"error": "The image could not be processed."}""", TestName = "AnErrorInsteadOfAnAnswer")]
    [TestCase("""{"answer": null}""", TestName = "NullInsteadOfAnAnswer")]
    [TestCase("""{"answer": " "}""", TestName = "AnEmptyAnswer")]
    public void AnUnusableAnswerAnswersNothing(string answer)
    {
        var result = ImageQuestionOperation.ReadAnswer(answer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Answer, Is.Empty);
            Assert.That(result.Reason, Is.Not.Empty);
        }
    }

    [Test]
    public void TheQuestionReachesTheModel() => Assert.That(ImageQuestionOperation.UserPromptOf(" Is one of them red? "), Does.EndWith("Is one of them red?"));
}