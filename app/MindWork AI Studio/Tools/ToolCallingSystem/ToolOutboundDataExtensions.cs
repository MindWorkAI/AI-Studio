using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem;

public static class ToolOutboundDataExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolOutboundDataExtensions).Namespace, nameof(ToolOutboundDataExtensions));

    /// <param name="outboundData">Where a tool sends data.</param>
    extension(ToolOutboundData outboundData)
    {
        /// <summary>
        /// Where the tool sends data, as users read it.
        /// </summary>
        public string Name => outboundData switch
        {
            ToolOutboundData.NONE => TB("Sends no data to other services"),
            ToolOutboundData.CONFIGURED_SERVICE => TB("Sends data only to services configured in AI Studio"),
            ToolOutboundData.THIRD_PARTY_QUERIES => TB("Sends queries of the AI to external services"),
            ToolOutboundData.MODEL_CHOSEN_ADDRESSES => TB("Contacts addresses which the AI chooses"),

            _ => TB("It is unknown where the tool sends data"),
        };
    }
}