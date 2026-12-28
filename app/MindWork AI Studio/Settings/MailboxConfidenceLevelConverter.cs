using AIStudio.Provider;

namespace AIStudio.Settings;

/// <summary>
/// Reads and writes the confidence level of a mailbox.
/// </summary>
/// <remarks>
/// A mailbox with the level NONE is closed to every provider, while HIGH would open it to some.
/// </remarks>
internal sealed class MailboxConfidenceLevelConverter() : SettingsEnumConverter<ConfidenceLevel>(ConfidenceLevel.NONE);