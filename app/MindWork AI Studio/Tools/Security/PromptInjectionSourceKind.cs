namespace AIStudio.Tools.Security;

public enum PromptInjectionSourceKind
{
    UNKNOWN = 0,
    WEB_CONTENT,
    FILE_CONTENT,
    CHAT_ATTACHMENT,
    RETRIEVAL_CONTEXT,
    DATA_SOURCE_DESCRIPTION,
    MAIL_CONTENT,
    MODEL_ANSWER,
    TOOL_RESULT,
    TOOL_DEFINITION,
    FILE_NAMES,
}