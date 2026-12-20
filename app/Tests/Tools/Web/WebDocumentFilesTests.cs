using AIStudio.Tools;
using AIStudio.Tools.Web;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks the files a document from the web is downloaded to.
/// </summary>
/// <remarks>
/// A document of the intranet must not stay on the disk once it was read. The files lie in the
/// temporary folder of AI Studio, which the start empties, so what a crash left behind goes as well.
/// These tests set that folder while they run and must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class WebDocumentFilesTests
{
    private string dataDirectory = string.Empty;

    [SetUp]
    public void CreateDataDirectory()
    {
        this.dataDirectory = Path.Join(Path.GetTempPath(), $"ai-studio-web-documents-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.dataDirectory);
        TemporaryFiles.Initialize(this.dataDirectory, NullLogger.Instance);
    }

    [TearDown]
    public void RestoreTheFolderOfTheTests()
    {
        TemporaryFiles.Initialize(TestHost.DATA_DIRECTORY, NullLogger.Instance);
        if (Directory.Exists(this.dataDirectory))
            Directory.Delete(this.dataDirectory, true);
    }

    [Test]
    public void APathLiesInTheTemporaryFolderIsRandomAndCarriesNoExtension()
    {
        var first = WebDocumentFiles.CreatePath();
        var second = WebDocumentFiles.CreatePath();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Path.GetDirectoryName(first), Is.EqualTo(Path.Join(this.dataDirectory, TemporaryFiles.FOLDER_NAME)));
            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(Path.GetExtension(first), Is.Empty, "Without an extension, the runtime decides the format by the content alone.");
            Assert.That(File.Exists(first), Is.False);
        }
    }

    [Test]
    public void TheReaderUsesTheTemporaryFolderByDefault()
    {
        var reader = new WebDocumentReader(null!, NullLogger<WebDocumentReader>.Instance);
        Assert.That(Path.GetDirectoryName(reader.CreatePath()), Is.EqualTo(Path.Join(this.dataDirectory, TemporaryFiles.FOLDER_NAME)));
    }

    [Test]
    public void DeletingAMissingFileIsNoError()
    {
        Assert.DoesNotThrow(() => WebDocumentFiles.Delete(Path.Join(this.dataDirectory, "missing"), NullLogger.Instance));
    }
}