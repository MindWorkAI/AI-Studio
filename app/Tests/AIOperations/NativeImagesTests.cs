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
    public void OnlyTheAIOperationsSendImagesWhateverTheSettingsSay()
    {
        const string FLAG = nameof(ChatThread.RuntimeImagesAreNative);
        var places = Directory.EnumerateFiles(AppSourceDirectory(), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(AppSourceDirectory(), "*.razor", SearchOption.AllDirectories))
            .Where(path => !IsBuildOutput(path) && File.ReadAllText(path).Contains($"{FLAG} ="))
            .Select(Path.GetFileName);

        Assert.That(places, Is.EquivalentTo(new[] { "AIOperationBase.cs" }));
    }

    private static bool IsBuildOutput(string path) => Path.GetRelativePath(AppSourceDirectory(), path).Split(Path.DirectorySeparatorChar)[0] is "bin" or "obj";

    private static string AppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "MindWork AI Studio"));
}