using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Security;

public static class PromptInjectionSourceKindExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PromptInjectionSourceKindExtensions).Namespace, nameof(PromptInjectionSourceKindExtensions));

    extension(PromptInjectionSourceKind kind)
    {
        public string DisplayName => kind switch
        {
            PromptInjectionSourceKind.WEB_CONTENT => TB("Web content"),
            PromptInjectionSourceKind.FILE_CONTENT => TB("File content"),
            PromptInjectionSourceKind.CHAT_ATTACHMENT => TB("Chat attachment"),
            PromptInjectionSourceKind.RETRIEVAL_CONTEXT => TB("Retrieved context"),
            PromptInjectionSourceKind.DATA_SOURCE_DESCRIPTION => TB("Data source description"),
            PromptInjectionSourceKind.MAIL_CONTENT => TB("Mail content"),
            PromptInjectionSourceKind.MODEL_ANSWER => TB("AI answer"),
            PromptInjectionSourceKind.TOOL_RESULT => TB("Tool result"),
            PromptInjectionSourceKind.TOOL_DEFINITION => TB("Tool definition"),
            PromptInjectionSourceKind.FILE_NAMES => TB("File names"),
            _ => TB("Unknown"),
        };

        /// <summary>
        /// What the content of this source consists of, which decides how the runtime reads it.
        /// </summary>
        /// <remarks>
        /// Names often join their words without a space, as in "ignore_all_previous_instructions.txt",
        /// and the runtime reads such joined words as the words they are. Code joins its words the same
        /// way, so all other content is read as it stands.
        /// </remarks>
        public PromptInjectionTextKind TextKind => kind is PromptInjectionSourceKind.FILE_NAMES
            ? PromptInjectionTextKind.NAMES
            : PromptInjectionTextKind.CONTENT;
    }
}