using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Checks which texts name a paper at arXiv.
/// </summary>
/// <remarks>
/// The addresses AI Studio asks are built from these IDs, and a model writes them. So whatever is no ID is refused.
/// </remarks>
[TestFixture]
public sealed class ArxivIdTests
{
    [TestCase("arxiv:2305.06983v2", "arxiv:2305.06983v2", "https://arxiv.org/abs/2305.06983v2")]
    [TestCase("arXiv:2305.06983", "arxiv:2305.06983", "https://arxiv.org/abs/2305.06983")]
    [TestCase(" arxiv: 0704.0001V1 ", "arxiv:0704.0001v1", "https://arxiv.org/abs/0704.0001v1")]
    [TestCase("2305.06983", "arxiv:2305.06983", "https://arxiv.org/abs/2305.06983")]
    [TestCase(" 2612.46421v1", "arxiv:2612.46421v1", "https://arxiv.org/abs/2612.46421v1")]
    [TestCase("hep-th/9711200", "arxiv:hep-th/9711200", "https://arxiv.org/abs/hep-th/9711200")]
    [TestCase("arxiv:hep-th/9711200v3", "arxiv:hep-th/9711200v3", "https://arxiv.org/abs/hep-th/9711200v3")]
    [TestCase("arxiv:Hep-Th/9711200", "arxiv:hep-th/9711200", "https://arxiv.org/abs/hep-th/9711200")]
    [TestCase("arxiv:math.GT/0309136", "arxiv:math/0309136", "https://arxiv.org/abs/math/0309136")]
    [TestCase("arxiv:cond-mat.str-el/0601001v1", "arxiv:cond-mat/0601001v1", "https://arxiv.org/abs/cond-mat/0601001v1")]
    [TestCase("http://arxiv.org/abs/2305.06983v2", "arxiv:2305.06983v2", "https://arxiv.org/abs/2305.06983v2")]
    [TestCase("https://www.arxiv.org/abs/2305.06983/", "arxiv:2305.06983", "https://arxiv.org/abs/2305.06983")]
    [TestCase("https://arxiv.org/pdf/2305.06983v2", "arxiv:2305.06983v2", "https://arxiv.org/abs/2305.06983v2")]
    [TestCase("https://arxiv.org/pdf/hep-th/9711200v3.pdf", "arxiv:hep-th/9711200v3", "https://arxiv.org/abs/hep-th/9711200v3")]
    [TestCase("https://arxiv.org/html/2305.06983v2#S3.SS2", "arxiv:2305.06983v2", "https://arxiv.org/abs/2305.06983v2")]
    [TestCase("https://export.arxiv.org/abs/2305.06983?context=cs", "arxiv:2305.06983", "https://arxiv.org/abs/2305.06983")]
    public void AnIdOrAnAddressNamesAPaper(string text, string expectedId, string expectedAddress)
    {
        Assert.That(ArxivId.TryParse(text, out var id), Is.True);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(id!.ToString(), Is.EqualTo(expectedId));
            Assert.That(id.AbstractAddress, Is.EqualTo(expectedAddress));
        }
    }

    [TestCase("")]
    [TestCase("2305")]
    [TestCase("2305.069831")]
    [TestCase("12345678")]
    [TestCase("10.1145/3292500")]
    [TestCase("PMC1234567")]
    [TestCase("paper 2305.06983")]
    [TestCase("arxiv:")]
    [TestCase("arxiv:2313.06983")]
    [TestCase("arxiv:2305.069831")]
    [TestCase("arxiv:2305.06983v0")]
    [TestCase("arxiv:2305.06983v99999")]
    [TestCase("arxiv:2305.06983v2/../../admin")]
    [TestCase("arxiv:2305.06983?x=1")]
    [TestCase("arxiv:hep-th/97112003")]
    [TestCase("arxiv:../9711200")]
    [TestCase("arxiv:２３０５.06983")]
    [TestCase("doi:10.48550/arXiv.2305.06983")]
    [TestCase("https://arxiv.org/abs/")]
    [TestCase("https://arxiv.org/list/cs/new")]
    [TestCase("https://arxiv.org/api/errors")]
    [TestCase("https://arxiv.org:8443/abs/2305.06983")]
    [TestCase("https://arxiv.org.example.org/abs/2305.06983")]
    [TestCase("ftp://arxiv.org/abs/2305.06983")]
    [TestCase("https://arxiv.org/abs/2305.06983%2F..%2Fadmin")]
    public void AnythingElseIsRefused(string text) => Assert.That(ArxivId.TryParse(text, out _), Is.False);

    [TestCase("https://arxiv.org/pdf/2305.06983v2", true)]
    [TestCase("http://www.arxiv.org/pdf/hep-th/9711200.pdf", true)]
    [TestCase("https://arxiv.org/abs/2305.06983v2", false)]
    [TestCase("https://arxiv.org/html/2305.06983v2", false)]
    [TestCase("arxiv:2305.06983v2", false)]
    [TestCase("2305.06983v2", false)]
    [TestCase("https://arxiv.org/pdf/", false)]
    public void OnlyItsAddressNamesThePdfFile(string text, bool expected)
    {
        ArxivId.TryParse(text, out _, out var namesPdfFile);

        Assert.That(namesPdfFile, Is.EqualTo(expected));
    }

    [Test]
    public void TheFormOfTheIdTellsWhetherItNamesAnArchive()
    {
        ArxivId.TryParse("arxiv:hep-th/9711200v3", out var oldId);
        ArxivId.TryParse("arxiv:2305.06983v2", out var newId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(oldId, Is.EqualTo(new ArxivId("hep-th/9711200", 3)));
            Assert.That(oldId!.HasArchive, Is.True);
            Assert.That(newId, Is.EqualTo(new ArxivId("2305.06983", 2)));
            Assert.That(newId!.HasArchive, Is.False);
        }
    }
}