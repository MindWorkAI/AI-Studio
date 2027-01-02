namespace AIStudio.Tools.DataBackup;

/// <summary>
/// What an entry of the backup contents holds, and with it, whether it belongs into a backup.
/// </summary>
public enum DataBackupEntryKind
{
    /// <summary>
    /// The settings. A backup leaves out what a configuration plugin of the organization manages.
    /// </summary>
    SETTINGS,

    /// <summary>
    /// The chats of the workspaces, with their managed attachments, such as transcripts.
    /// </summary>
    WORKSPACES,

    /// <summary>
    /// The temporary chats, with their managed attachments, such as transcripts.
    /// </summary>
    TEMPORARY_CHATS,

    /// <summary>
    /// What the chats received besides their messages, such as the content of attached files and the
    /// results of tools. It belongs to the chats, so every backup takes it along, like them.
    /// </summary>
    CHAT_PROVENANCE,

    /// <summary>
    /// The plugins of the user. A backup leaves out the plugins of the organization.
    /// </summary>
    PLUGINS,

    /// <summary>
    /// The copies of the tokenizers the user chose for a provider.
    /// </summary>
    TOKENIZERS,

    /// <summary>
    /// The projects of the Visual Briefing Assistant.
    /// </summary>
    VISUAL_BRIEFINGS,

    /// <summary>
    /// The preparations of the BeyondFacts Lab.
    /// </summary>
    BEYOND_FACTS_LAB,

    /// <summary>
    /// The presets, the results, and the comparison series with their chats of the Model Comparison assistant.
    /// </summary>
    MODEL_COMPARISONS,

    /// <summary>
    /// The sessions of the agent team, with their plans, chats, materials, and results.
    /// </summary>
    AGENT_SESSIONS,

    /// <summary>
    /// The SQLite index of the data sources: which files are embedded, and their text chunks.
    /// </summary>
    DATA_SOURCE_INDEX,

    /// <summary>
    /// The vector stores, which hold the embeddings of the data sources.
    /// </summary>
    VECTOR_STORES,

    /// <summary>
    /// The transcripts of the audio and video files of the data sources, and of those which an AI had transcribed with
    /// the Files tools. Making them again costs money.
    /// </summary>
    MEDIA_TRANSCRIPTS,

    /// <summary>
    /// The descriptions of the images which users attached or which the AI read in their folders, and the answers about
    /// them. Making them again costs money.
    /// </summary>
    IMAGE_DESCRIPTIONS,

    /// <summary>
    /// The analyses of the document templates, which say what their fields and parts mean. Making them again costs money.
    /// </summary>
    DOCUMENT_TEMPLATE_ANALYSES,

    /// <summary>
    /// The copies of the settings which every version of AI Studio keeps for itself.
    /// </summary>
    SETTINGS_OF_OTHER_VERSIONS,

    /// <summary>
    /// The plugins which come with AI Studio, such as the language packs.
    /// </summary>
    BUILT_IN_PLUGINS,

    /// <summary>
    /// The plugins which the organization deploys, or tries out for one session.
    /// </summary>
    ORGANIZATION_PLUGINS,

    /// <summary>
    /// Files AI Studio needs only for a moment, while it works on something, and removes again.
    /// </summary>
    TEMPORARY_FILES,

    /// <summary>
    /// The scientific papers which the AI read. They stay for a few days only, and AI Studio loads them again.
    /// </summary>
    SCIENTIFIC_PAPERS,

    /// <summary>
    /// Tools AI Studio downloaded, which depend on the OS, such as Pandoc.
    /// </summary>
    DOWNLOADED_TOOLS,

    /// <summary>
    /// The keys with which the user interface protects its data. Only the Flatpak keeps them in the data
    /// folder, since the home folder is read-only there, and AI Studio creates new ones when they are missing.
    /// </summary>
    INTERFACE_KEYS,

    /// <summary>
    /// The newest version of AI Studio installed on this computer. A backup leaves it out, because it says
    /// nothing about another computer.
    /// </summary>
    NEWEST_INSTALLED_VERSION,

    /// <summary>
    /// The log files.
    /// </summary>
    LOGS,
}