using System.Text;

using AIStudio.AIOperations.ImageDescription;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Shortens what a model said about an image to what a result of Read Image may hold, and writes it for the user.
/// </summary>
internal static class ImageDescriptionText
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ImageDescriptionText).Namespace, nameof(ImageDescriptionText));

    /// <summary>
    /// Keeps as much of a description and an answer as fits into a number of characters.
    /// </summary>
    /// <remarks>
    /// What the model asked for comes first: the answer to its question, then the description, then the objects, and the
    /// text in the image last. That text is by far the longest part of a scanned page, and a question about it brings
    /// what the cut left out. An object stays whole or goes, since half of its details may say the opposite.
    /// </remarks>
    /// <param name="image">The description, after the filter against prompt injections.</param>
    /// <param name="answer">The answer to the question of the model, after the filter as well; empty for none.</param>
    /// <param name="isAnswerMissing">Whether the model asked a question which got no usable answer.</param>
    /// <param name="maxCharacters">How many characters the texts may have together.</param>
    /// <returns>What was kept, and what is missing.</returns>
    public static KeptImageDescription KeepWithin(DescribedImage image, string answer, bool isAnswerMissing, int maxCharacters)
    {
        List<string> issues = [];
        if (isAnswerMissing)
            issues.Add("There is no 'answer', since the AI model which looked at the image gave no usable one to the question about it.");

        var room = maxCharacters;
        var keptAnswer = Cut(answer, "answer", ref room, issues);
        var description = Cut(image.Description, "description", ref room, issues);

        List<DescribedObject> objects = [];
        foreach (var entry in image.Objects)
        {
            var length = entry.Name.Length + entry.Count.Length + entry.Details.Length;
            if (length > room)
                break;

            objects.Add(entry);
            room -= length;
        }

        if (objects.Count < image.Objects.Count)
            issues.Add($"'objects' holds only the first {objects.Count} of {image.Objects.Count} entries, since more do not fit.");

        var text = Cut(image.Text, "text", ref room, issues);
        return new KeptImageDescription(new DescribedImage { Description = description, Objects = objects, Text = text }, keptAnswer, maxCharacters - room, issues);
    }

    /// <summary>
    /// Writes a result as the user reads it below the answer of the AI: everything the AI received, in the order of the result.
    /// </summary>
    /// <remarks>
    /// The text in the image stands in a code block: it comes from the image as it is, so nothing in it should turn into
    /// a heading, a link, or an image to load.
    /// </remarks>
    /// <param name="kept">What the AI received.</param>
    /// <returns>The result as Markdown.</returns>
    public static string WriteForUser(KeptImageDescription kept)
    {
        var image = kept.Image;
        List<string> parts = [];
        if (image.Description.Length > 0)
            parts.Add(image.Description);

        if (image.Objects.Count > 0)
            parts.Add(WriteObjects(image.Objects));

        if (image.Text.Length > 0)
        {
            var fence = MarkdownFence.Around([image.Text]);
            parts.Add($"**{TB("Text in the image")}**\n\n{fence}\n{image.Text}\n{fence}");
        }

        if (kept.Answer.Length > 0)
            parts.Add($"**{TB("Answer to the question of the AI")}**\n\n{kept.Answer}");

        return string.Join("\n\n", parts);
    }

    private static string WriteObjects(IReadOnlyList<DescribedObject> objects)
    {
        var text = new StringBuilder();
        text.Append("**").Append(TB("Objects in the image")).Append("**\n");
        foreach (var entry in objects)
        {
            text.Append("\n- ").Append(entry.Name);
            if (entry.Count.Length > 0)
                text.Append(" (").Append(entry.Count).Append(')');

            if (entry.Details.Length > 0)
                text.Append(": ").Append(entry.Details);
        }

        return text.ToString();
    }

    /// <summary>
    /// Keeps the beginning of a text, behind a line break or a space where that keeps enough of it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="name">The name of the text in the result.</param>
    /// <param name="room">How many characters are left, which the kept ones take away from.</param>
    /// <param name="issues">Gets an entry when the text was cut.</param>
    private static string Cut(string text, string name, ref int room, List<string> issues)
    {
        var kept = FilePartText.CutIndex(text, Math.Max(0, room));
        room -= kept;
        if (kept == text.Length)
            return text;

        issues.Add($"'{name}' holds only the first {kept} of {text.Length} characters, since more do not fit.");
        return text[..kept];
    }
}