using AIStudio.Tools.PluginSystem;

namespace AIStudio.Settings.DataModel;

public static class ChatPageReturnBehaviorExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ChatPageReturnBehaviorExtensions).Namespace, nameof(ChatPageReturnBehaviorExtensions));

    /// <param name="behavior">What the chat page shows when the user returns to it.</param>
    extension(ChatPageReturnBehavior behavior)
    {
        public string Description => behavior switch
        {
            ChatPageReturnBehavior.START_NEW_CHAT => TB("Start a new chat"),
            ChatPageReturnBehavior.REOPEN_LAST_CHAT => TB("Reopen the last chat until AI Studio closes"),
            ChatPageReturnBehavior.REOPEN_LAST_CHAT_AFTER_RESTART => TB("Reopen the last chat, also after a restart"),

            _ => TB("Unknown behavior"),
        };

        /// <summary>
        /// Whether the chat page shows the chat again which was open when the user left it.
        /// </summary>
        public bool ReopensLastChat => behavior is ChatPageReturnBehavior.REOPEN_LAST_CHAT or ChatPageReturnBehavior.REOPEN_LAST_CHAT_AFTER_RESTART;

        /// <summary>
        /// Whether the chat page shows the saved chat again which was open last before AI Studio closed.
        /// </summary>
        public bool ReopensLastChatAfterRestart => behavior is ChatPageReturnBehavior.REOPEN_LAST_CHAT_AFTER_RESTART;
    }
}