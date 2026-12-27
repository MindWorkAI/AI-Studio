using AIStudio.Tools.Security;

namespace AIStudio.Tests.Tools.Security;

/// <summary>
/// Shows a text which names files the way a model reads it when the filter has nothing to remove.
/// </summary>
internal static class TextWithNamesExtensions
{
    /// <param name="text">The text.</param>
    extension(TextWithNames text)
    {
        /// <summary>
        /// The text with its names as they are.
        /// </summary>
        public string Unfiltered => text.With(text.TextsToFilter.Select(name => name.Text));
    }
}