using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools;

public static class CommonLanguageExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CommonLanguageExtensions).Namespace, nameof(CommonLanguageExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(CommonLanguageExtensions).Namespace, nameof(CommonLanguageExtensions));
    
    extension(CommonLanguages language)
    {
        public string Name => language switch
        {
            CommonLanguages.AS_IS => TB("Do not change the language"),
        
            CommonLanguages.EN_US => TB("English (US)"),
            CommonLanguages.EN_GB => TB("English (UK)"),
            CommonLanguages.ZH_CN => TB("Chinese (Simplified)"),
            CommonLanguages.HI_IN => TB("Hindi (India)"),
            CommonLanguages.ES_ES => TB("Spanish (Spain)"),
            CommonLanguages.FR_FR => TB("French (France)"),
            CommonLanguages.DE_DE => TB("German (Germany)"),
            CommonLanguages.DE_AT => TB("German (Austria)"),
            CommonLanguages.DE_CH => TB("German (Switzerland)"),
            CommonLanguages.JA_JP => TB("Japanese (Japan)"),
            CommonLanguages.RU_RU => TB("Russian (Russia)"),
            
            _ => TB("Other"),
        };

        public string IETFTag => language switch
        {
            CommonLanguages.AS_IS => string.Empty,
        
            CommonLanguages.EN_US => "en-US",
            CommonLanguages.EN_GB => "en-GB",
            CommonLanguages.ZH_CN => "zh-CN",
            CommonLanguages.HI_IN => "hi-IN",
            CommonLanguages.ES_ES => "es-ES",
            CommonLanguages.FR_FR => "fr-FR",
            CommonLanguages.DE_DE => "de-DE",
            CommonLanguages.DE_AT => "de-AT",
            CommonLanguages.DE_CH => "de-CH",
            CommonLanguages.JA_JP => "ja-JP",
            CommonLanguages.RU_RU => "ru-RU",

            _ => string.Empty,
        };

        public string PromptSummarizing(string customLanguage) => language switch
        {
            CommonLanguages.AS_IS => "Use the language the text is written in for the summary.",
            CommonLanguages.OTHER => $"Output your summary in {customLanguage}.",

            _ => $"Output your summary in {language.Name} ({language}).",
        };

        public string PromptTranslation(string customLanguage) => language switch
        {
            CommonLanguages.OTHER => $"Translate the source text to {customLanguage}.",

            _ => $"Translate the source text to {language.Name} ({language}).",
        };

        public string PromptGeneralPurpose(string customLanguage) => language switch
        {
            CommonLanguages.AS_IS => "Use the language the user input is written in for the output.",
            CommonLanguages.OTHER => $"use the language {customLanguage} for your output.",

            _ => $"Use the language {language.Name} ({language}) for your output.",
        };

        /// <summary>
        /// Names the chosen language in a prompt, e.g., the language whose rules a check of spelling and grammar
        /// applies; null when the user chose none, so that the prompt names the language of the text instead.
        /// </summary>
        /// <remarks>
        /// The name of a common language comes in the language of the user interface, so its code follows it.
        /// </remarks>
        /// <param name="customLanguage">The language the user entered for OTHER.</param>
        public string? PromptLanguageName(string customLanguage) => language switch
        {
            CommonLanguages.AS_IS => null,
            CommonLanguages.OTHER => string.IsNullOrWhiteSpace(customLanguage) ? null : customLanguage,

            _ => $"{language.Name} ({language})",
        };

        public string NameSelecting
        {
            get
            {
                if(language is CommonLanguages.AS_IS)
                    return TA("Please select the target language");
            
                return language.Name;
            }
        }

        public string NameSelectingOptional
        {
            get
            {
                if(language is CommonLanguages.AS_IS)
                    return TB("Do not specify the language");
            
                return language.Name;
            }
        }
    }
}
