using AIStudio.Tools.PluginSystem;

namespace AIStudio.Settings.DataModel;

public static class SendToChatDataSourceBehaviorExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SendToChatDataSourceBehaviorExtensions).Namespace, nameof(SendToChatDataSourceBehaviorExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(SendToChatDataSourceBehaviorExtensions).Namespace, nameof(SendToChatDataSourceBehaviorExtensions));

    extension(SendToChatDataSourceBehavior behavior)
    {
        public string Description => behavior switch
        {
            SendToChatDataSourceBehavior.NO_DATA_SOURCES => TB("Use no data sources, when sending an assistant result to a chat"),
            SendToChatDataSourceBehavior.APPLY_STANDARD_CHAT_DATA_SOURCE_OPTIONS => TB("Apply standard chat data source options, when sending an assistant result to a chat"),
            SendToChatDataSourceBehavior.KEEP_ASSISTANT_DATA_SOURCES => TA("Keep the data sources of the assistant, when sending an assistant result to a chat"),

            _ => TB("Unknown behavior"),
        };

        /// <summary>
        /// Chooses the data source options of a chat which continues the result of an assistant.
        /// </summary>
        /// <remarks>
        /// The chat starts with a copy of the thread of the assistant, the data source options of its run included. Unless
        /// the user keeps them, they are replaced, so that a chat never searches the data sources of an assistant without
        /// the user having chosen so. What the passages of the assistant demanded stays with the thread either way.
        /// </remarks>
        /// <param name="optionsOfTheAssistant">The data source options of the assistant's run.</param>
        /// <param name="chatDefaults">The data source options new chats start with.</param>
        /// <returns>New options for the chat.</returns>
        public DataSourceOptions ChooseDataSourceOptions(DataSourceOptions optionsOfTheAssistant, DataSourceOptions chatDefaults) => behavior switch
        {
            SendToChatDataSourceBehavior.APPLY_STANDARD_CHAT_DATA_SOURCE_OPTIONS => chatDefaults.CreateCopy(),
            SendToChatDataSourceBehavior.KEEP_ASSISTANT_DATA_SOURCES => optionsOfTheAssistant.CreateCopy(),

            _ => new() { DisableDataSources = true },
        };
    }
}