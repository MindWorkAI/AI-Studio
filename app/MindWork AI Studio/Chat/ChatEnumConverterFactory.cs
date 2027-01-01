using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

using AIStudio.Assistants;
using AIStudio.Assistants.ERI;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ERIClient.DataModel;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem;

using ERIContentType = AIStudio.Tools.ERIClient.DataModel.ContentType;

namespace AIStudio.Chat;

/// <summary>
/// Knows for every enumeration of a chat what a value counts as which this version of AI Studio does not know.
/// </summary>
/// <remarks>
/// Organizations update late, so a chat may come from a newer version. Without an entry here, a single unknown
/// name keeps the whole chat from loading, and no update can teach an older version afterward. Hence, every
/// enumeration which a chat stores needs an entry, which ChatEnumConverterFactoryTests checks.<br/><br/>
///
/// Storing the chat replaces the unknown name by the value from here. Where the newer version needs the name back,
/// because the data next to it is worth nothing without it, store the name as a text instead, as
/// ContentPresentation.Kind and ChatChartSpec.TypeName do.
/// </remarks>
internal sealed class ChatEnumConverterFactory : JsonConverterFactory
{
    private static readonly FrozenDictionary<Type, Func<JsonSerializerOptions, JsonConverter>> CONVERTERS = new[]
    {
        //
        // What protects the data of the user falls back to the strictest value, never merely to a neutral one: a chat
        // may become stricter than it was, but never more permissive. No value may be added above the strictest one,
        // since older versions would take it for the one named here:
        //
        For(ConfidenceLevel.HIGH),
        For(DataSourceSecurity.SELF_HOSTED),
        For(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES),

        // Every folder of a chat may be read, so this is the least there is:
        For(ChatFolderAccess.READ),

        // Only shown: what the user allowed for the whole chat is stored apart from it, see ChatThread.ApprovedToolIds.
        For(ToolApprovalDecision.NONE),
        For(OutboundDataOrigin.NONE),

        //
        // The messages. An image of an unknown source is looked for on this computer, where there is none, instead of
        // being loaded from the web, and an attachment of an unknown type is not sent:
        //
        For(ChatRole.UNKNOWN),
        For(ContentType.UNKNOWN),
        For(ERIContentType.UNKNOWN),
        For(ContentImageSource.LOCAL_PATH),
        For(FileAttachmentType.FORBIDDEN),
        For(EarlyAnswerEndReason.OTHER),
        For(ToolInvocationTraceStatus.NONE),
        For(ChatSystemPromptSource.ASSISTANT),

        // The sources, where the AI is the weakest claim about who named one:
        For(SourceOrigin.LLM),
        For(RetrievalContentCategory.UNKNOWN),
        For(RetrievalContentType.UNKNOWN),
        For(PaperForm.NONE),
        For(BibliographicReferenceType.UNKNOWN),
        For(PromptInjectionSourceKind.UNKNOWN),
        For(PromptInjectionFindingCategory.UNKNOWN),

        // The data sources:
        For(DataSourceRetrievalMode.SEMANTIC_SEARCH),
        For(DataSourceType.NONE),
        For(AuthMethod.NONE),
        For(DataSourceERIUsernamePasswordMode.USER_MANAGED),
        For(ERIVersion.NONE),
    }.ToFrozenDictionary();

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) => CONVERTERS.ContainsKey(typeToConvert);

    /// <inheritdoc />
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) => CONVERTERS[typeToConvert](options);

    private static KeyValuePair<Type, Func<JsonSerializerOptions, JsonConverter>> For<TEnum>(TEnum whenUnknown) where TEnum : struct, Enum => new(typeof(TEnum), options => new ChatEnumConverter<TEnum>(whenUnknown, options));
}