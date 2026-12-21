namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What became of saving the settings of tools: everything was saved, or everything but a secret the keyring refused.
/// </summary>
/// <remarks>
/// Only the keyring of the operating system can refuse, e.g., when its collection is locked or the
/// user dismissed its prompt. The other settings are saved either way. The user has to learn that
/// the password or API key they typed is not stored, or the one they cleared not removed, instead of
/// finding out when the tool fails or still uses the old key.
/// </remarks>
/// <param name="FieldName">The field whose secret the keyring refused, or empty when everything was saved.</param>
/// <param name="Issue">Why the keyring refused it, translated for the user, or empty when everything was saved.</param>
public sealed record ToolSettingsSaveResult(string FieldName, string Issue)
{
    /// <summary>
    /// Everything was saved.
    /// </summary>
    public static readonly ToolSettingsSaveResult NONE = new(string.Empty, string.Empty);

    /// <summary>
    /// Whether everything was saved.
    /// </summary>
    public bool IsSaved => string.IsNullOrEmpty(this.FieldName);
}