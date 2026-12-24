using System.Globalization;
using System.Text;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Removes the secrets of a call from every text a tool plugin hands on.
/// </summary>
/// <remarks>
/// Lua never sees a secret: the host keeps passwords, tokens, and keys and puts them in where they
/// are needed, such as into the login of a database. An answer of such a server may still repeat
/// one, e.g., in an error message, and the plugin could pass it on. So the result, the errors, the
/// refusals, and the log lines of a call go through this redactor before they reach the model, the
/// user, or the log.<br/><br/>
/// A secret counts in the Unicode form it was entered in as well as in the forms NFC and NFD, since
/// a server may answer in another form than the user typed. A secret of white space only is left
/// alone: removing it would wreck every text without protecting anything.
/// </remarks>
/// <param name="secrets">The secrets of the call.</param>
public sealed class SecretRedactor(IEnumerable<string> secrets)
{
    /// <summary>
    /// What stands where a secret was.
    /// </summary>
    public const string MASK = "[REDACTED]";

    /// <summary>
    /// The redactor of a call without secrets.
    /// </summary>
    public static readonly SecretRedactor NONE = new([]);

    // The longest first, so that a secret inside another one leaves no part of the other behind:
    private readonly string[] secrets = secrets
        .Where(secret => !string.IsNullOrWhiteSpace(secret))
        .SelectMany(secret => new[] { secret, secret.Normalize(NormalizationForm.FormC), secret.Normalize(NormalizationForm.FormD) })
        .Distinct(StringComparer.Ordinal)
        .OrderByDescending(secret => secret.Length)
        .ToArray();

    /// <summary>
    /// Removes every secret from a text.
    /// </summary>
    /// <param name="text">The text, as a plugin handed it on.</param>
    /// <returns>The text, with MASK where a secret was.</returns>
    public string Redact(string text)
    {
        foreach (var secret in this.secrets)
            text = text.Replace(secret, MASK, StringComparison.Ordinal);

        return text;
    }

    /// <summary>
    /// Makes one line for the log out of a text: without secrets, without line breaks, and at most MAX_LOG_LINE_LENGTH characters long.
    /// </summary>
    /// <remarks>
    /// A line break would let a plugin write a line which looks as if AI Studio wrote it. The secrets
    /// are removed before and after the line breaks are replaced, since a secret may contain a space
    /// which a line break of the text stood for.
    /// </remarks>
    /// <param name="text">The text, as a plugin or a Lua error handed it on.</param>
    /// <returns>The line for the log.</returns>
    public string ToLogLine(string text) => this.RedactAndShorten(this.Redact(text).ReplaceLineEndings(" "), ToolPluginLimits.MAX_LOG_LINE_LENGTH);

    /// <summary>
    /// Removes every secret from a text and shortens it.
    /// </summary>
    /// <remarks>
    /// The secrets are removed first, so that shortening cannot leave the beginning of one behind.
    /// </remarks>
    /// <param name="text">The text, as a plugin handed it on.</param>
    /// <param name="maxLength">How many characters the text may have, the ellipsis included.</param>
    /// <returns>The text, with MASK where a secret was, and at most maxLength characters long.</returns>
    public string RedactAndShorten(string text, int maxLength)
    {
        var redacted = this.Redact(text);
        if (redacted.Length <= maxLength)
            return redacted;

        // Cut between two whole characters, never inside a surrogate pair or before a combining mark:
        var cut = 0;
        while (cut < redacted.Length)
        {
            var next = cut + StringInfo.GetNextTextElementLength(redacted, cut);
            if (next > maxLength - 1)
                break;

            cut = next;
        }

        return $"{redacted[..cut]}…";
    }
}