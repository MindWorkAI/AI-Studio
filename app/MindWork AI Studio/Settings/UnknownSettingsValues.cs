using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

using AIStudio.AIOperations.PluginAudit;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;

namespace AIStudio.Settings;

/// <summary>
/// Knows for the enumerations of the settings what a name counts as which this version of AI Studio does not know.
/// </summary>
/// <remarks>
/// Such a name comes from a newer version, or from somebody who mistyped it. It gets replaced as soon as the settings
/// are stored, so a level which protects data must never become a looser one: that would last, even once the newer
/// version is back. No update can teach a released version anything afterward.<br/><br/>
///
/// Every enumeration missing here counts as the member with the underlying value 0. Hence, whoever adds one which
/// protects data adds it here, which UnknownSettingsValuesTests asks for. Three properties need another value than
/// their enumeration, see CustomConfidenceSchemeConverter, MailboxConfidenceLevelConverter, and
/// PluginAuditResultConverter.
/// </remarks>
internal static class UnknownSettingsValues
{
    private static readonly FrozenDictionary<Type, Enum> VALUES = new Enum[]
    {
        //
        // What protects the data of the user counts as the strictest value. No value may be added above it, since
        // older versions would take it for the one named here:
        //
        ConfidenceLevel.HIGH,
        ConfidenceSchemes.LOCAL_TRUST_ONLY,
        DataSourceSecurity.NOT_SPECIFIED,
        OutboundDataRestriction.ONLY_CONFIGURED_SERVICES,
        ToolApprovalMode.ASK_FOR_EVERY_TOOL,
        ImageInputMode.DISABLED,
        PluginAuditLevel.SAFE,
        EnterpriseEncryptionFormat.V2,

        // AI Studio neither connects to a mailbox nor signs in to it with these:
        MailboxTransportSecurity.UNKNOWN,
        MailboxAuthMethod.UNKNOWN,

        // The attachments and the images of a chat template, as in a chat, see ChatEnumConverterFactory:
        FileAttachmentType.FORBIDDEN,
        ContentImageSource.LOCAL_PATH,

        // Protects no data, but whoever waits for the version which fixes a bug has to hear about it:
        UpdateInterval.ONCE_STARTUP,
    }.ToFrozenDictionary(value => value.GetType());

    /// <summary>
    /// Finds what an unknown name of an enumeration counts as.
    /// </summary>
    /// <param name="enumType">The enumeration.</param>
    /// <param name="value">The value, or null when the enumeration has none of its own.</param>
    /// <returns>True when the enumeration has a value of its own.</returns>
    public static bool TryGet(Type enumType, [NotNullWhen(true)] out Enum? value) => VALUES.TryGetValue(enumType, out value);
}