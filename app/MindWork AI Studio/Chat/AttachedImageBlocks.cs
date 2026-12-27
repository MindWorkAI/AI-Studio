using System.Globalization;
using System.Text;

using AIStudio.Tools.Security;

namespace AIStudio.Chat;

/// <summary>
/// Writes what the model reads about the images attached to a message.
/// </summary>
/// <remarks>
/// The texts only state facts. In particular, a model which does not get an image learns that, instead of guessing what
/// the image shows, and AI Studio told the user why, see AttachedImageService.
/// </remarks>
internal static class AttachedImageBlocks
{
    /// <summary>
    /// How the text of a message names the attached images.
    /// </summary>
    /// <param name="images">The attached images, in the order of the message.</param>
    /// <param name="prepared">What the request does with them.</param>
    /// <returns>One text per image, whose names still have to pass the prompt injection filter; none when the images themselves go along, which say nothing about their names.</returns>
    public static IReadOnlyList<TextWithNames> NamesForAI(IReadOnlyList<FileAttachment> images, PreparedImages prepared) => prepared.Delivery switch
    {
        ImageDelivery.NATIVE => [],
        ImageDelivery.DESCRIBED => [..images.Select(image => image.DescribeForAI())],

        _ => [..images.Select(image => image.NameForAI())],
    };

    /// <summary>
    /// Appends one block per image to the text of a message.
    /// </summary>
    /// <param name="text">The text of the message for the model.</param>
    /// <param name="images">The attached images, in the order of the message.</param>
    /// <param name="names">The filtered texts of NamesForAI, one per image.</param>
    /// <param name="prepared">What the request does with the images.</param>
    public static void Append(StringBuilder text, IReadOnlyList<FileAttachment> images, IReadOnlyList<string> names, PreparedImages prepared)
    {
        text.AppendLineLF();
        if (prepared.Delivery is not ImageDelivery.DESCRIBED)
        {
            text.AppendLineLF("The following images are attached to this message. Neither the images nor a description of them reach you, so you do not know what they show:");
            for (var index = 0; index < images.Count; index++)
                text.Append("- ").Append(NumberOf(prepared, index)).Append(": ").AppendLineLF(names[index]);

            return;
        }

        text.AppendLineLF("The following images are attached to this message. You get them as texts: another AI model looked at each image and described it. It may have missed or misread a detail.");
        for (var index = 0; index < images.Count; index++)
        {
            text.AppendLineLF();
            text.AppendLineLF("---------------------------------------");
            text.AppendLineLF(NumberOf(prepared, index));
            text.AppendLineLF(names[index]);
            if (!prepared.Texts.TryGetValue(images[index].FilePath, out var imageText))
            {
                text.AppendLineLF("There is no description of this image, so you do not know what it shows.");
                continue;
            }

            AppendFenced(text, "What the image shows:", imageText.Description);
            if (imageText.Answer.Length > 0)
                AppendFenced(text, "What the image contributes to this message, according to that AI model:", imageText.Answer);
        }
    }

    private static string NumberOf(PreparedImages prepared, int index) => $"Image {(prepared.FirstNumber + index).ToString(CultureInfo.InvariantCulture)}";

    private static void AppendFenced(StringBuilder text, string heading, string content)
    {
        var fence = MarkdownFence.Around([content]);
        text.AppendLineLF(heading);
        text.AppendLineLF(fence);
        text.AppendLineLF(content);
        text.AppendLineLF(fence);
    }
}