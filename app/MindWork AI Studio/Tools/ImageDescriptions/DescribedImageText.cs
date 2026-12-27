using System.Text;

using AIStudio.AIOperations.ImageDescription;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Writes the description of an image as one text for a model which does not get the image.
/// </summary>
internal static class DescribedImageText
{
    /// <summary>
    /// Writes a description: what the image shows, the objects in it, and the text in it word for word.
    /// </summary>
    /// <param name="image">The description, after the filter against prompt injections.</param>
    /// <returns>The text, without a line break at its end.</returns>
    public static string WriteForModel(DescribedImage image)
    {
        var text = new StringBuilder(image.Description);
        if (image.Objects.Count > 0)
        {
            text.AppendLineLF().AppendLineLF().Append("Objects in the image:");
            foreach (var entry in image.Objects)
            {
                text.AppendLineLF().Append("- ").Append(entry.Name);
                if (entry.Count.Length > 0)
                    text.Append(" (").Append(entry.Count).Append(')');

                if (entry.Details.Length > 0)
                    text.Append(": ").Append(entry.Details);
            }
        }

        if (image.Text.Length > 0)
            text.AppendLineLF().AppendLineLF().AppendLineLF("Text in the image, word for word:").Append(image.Text);

        return text.ToString();
    }
}