using System.Runtime.CompilerServices;

using AIStudio.Chat;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks that only the AI operations send images past the filter against prompt injections.
/// </summary>
/// <remarks>
/// A chat or an assistant which set the flag would hand its attached images to a model with tools and a conversation,
/// whatever the settings say. The mode of the settings is the only way to do that, see AttachedImageService.
/// </remarks>
[TestFixture]
public sealed class NativeImagesTests
{
    [Test]
    public void OnlyTheAIOperationsSendImagesWhateverTheSettingsSay() =>
        Assert.That(FilesOfTheAppWhichContain($"{nameof(ChatThread.RuntimeImagesAreNative)} ="), Is.EquivalentTo(new[] { "AIOperationBase.cs" }));

    /// <summary>
    /// Checks that nobody notes on a message that its images go along as they are, except the service which reads the settings.
    /// </summary>
    /// <remarks>
    /// An assistant may take over what the service decided once for several requests, see ChatThread.RuntimeImagesArePrepared.
    /// It must not decide anything itself.
    /// </remarks>
    [Test]
    public void OnlyTheServiceDecidesThatImagesGoAlongAsTheyAre() =>
        Assert.That(FilesOfTheAppWhichContain($"({nameof(ImageDelivery)}.{nameof(ImageDelivery.NATIVE)}"), Is.EquivalentTo(new[] { "AttachedImageService.cs" }));

    private static IEnumerable<string?> FilesOfTheAppWhichContain(string text) => Directory.EnumerateFiles(AppSourceDirectory(), "*.cs", SearchOption.AllDirectories)
        .Concat(Directory.EnumerateFiles(AppSourceDirectory(), "*.razor", SearchOption.AllDirectories))
        .Where(path => !IsBuildOutput(path) && File.ReadAllText(path).Contains(text))
        .Select(Path.GetFileName);

    private static bool IsBuildOutput(string path) => Path.GetRelativePath(AppSourceDirectory(), path).Split(Path.DirectorySeparatorChar)[0] is "bin" or "obj";

    private static string AppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "MindWork AI Studio"));
}