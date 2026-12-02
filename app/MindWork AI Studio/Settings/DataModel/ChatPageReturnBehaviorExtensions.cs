using AIStudio.Tools.PluginSystem;

namespace AIStudio.Settings.DataModel;

public static class ChatPageReturnBehaviorExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ChatPageReturnBehaviorExtensions).Namespace, nameof(ChatPageReturnBehaviorExtensions));

    extension(ChatPageReturnBehavior behavior)
    {
        public string Description => behavior switch
        {
            ChatPageReturnBehavior.START_NEW_CHAT => TB("Start a new chat"),
            ChatPageReturnBehavior.RESTORE_LAST_CHAT => TB("Restore the last open chat"),

            _ => TB("Unknown behavior"),
        };
    }
}