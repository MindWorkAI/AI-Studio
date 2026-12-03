namespace AIStudio.Settings.DataModel;

/// <summary>
/// Which data sources a chat searches which continues the result of an assistant.
/// </summary>
public enum SendToChatDataSourceBehavior
{
    /// <summary>
    /// The chat searches no data sources until the user selects some.
    /// </summary>
    NO_DATA_SOURCES,

    /// <summary>
    /// The chat searches the data sources new chats start with, see DataChat.PreselectedDataSourceOptions.
    /// </summary>
    APPLY_STANDARD_CHAT_DATA_SOURCE_OPTIONS,

    /// <summary>
    /// The chat searches the data sources the assistant searched.
    /// </summary>
    KEEP_ASSISTANT_DATA_SOURCES,
}