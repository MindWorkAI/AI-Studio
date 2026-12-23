using System.Text;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Words what an assistant asks about the images it works with.
/// </summary>
internal static class AttachedImageQuestion
{
    /// <summary>
    /// Asks for everything in an image which instructions need, e.g., the rules of a policy or the prompt of a batch run.
    /// </summary>
    /// <remarks>
    /// The describing model only collects what the image shows. Following the instructions is up to the model of the
    /// assistant, which reads the answer next to the description.
    /// </remarks>
    /// <param name="instructions">The instructions, as the user or the organization wrote them.</param>
    /// <returns>The question; empty without instructions.</returns>
    public static string ByInstructions(string instructions) => string.IsNullOrWhiteSpace(instructions)
        ? string.Empty
        : new StringBuilder()
            .AppendLineLF("The image is a document, maybe one of several, which somebody else processes by the instructions below. What")
            .AppendLineLF("does it contribute to that? Give everything in the image the instructions ask for, with its exact values and")
            .AppendLineLF("wording, and say which of it the image does not show. Do not carry out the instructions yourself.")
            .AppendLineLF()
            .AppendLineLF("# Instructions")
            .Append(instructions)
            .ToString();
}