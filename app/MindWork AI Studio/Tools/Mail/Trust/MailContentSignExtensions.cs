namespace AIStudio.Tools.Mail.Trust;

public static class MailContentSignExtensions
{
    extension(MailContentSign sign)
    {
        /// <summary>
        /// What a sign does for a fraud.
        /// </summary>
        public MailContentSignGroup Group => sign switch
        {
            MailContentSign.ASKS_FOR_PAYMENT => MailContentSignGroup.DEMAND,
            MailContentSign.ASKS_FOR_LOGIN => MailContentSignGroup.DEMAND,
            MailContentSign.ASKS_FOR_SENSITIVE_DATA => MailContentSignGroup.DEMAND,
            MailContentSign.ASKS_TO_OPEN_ATTACHMENT => MailContentSignGroup.DEMAND,

            MailContentSign.PRETENDS_TO_BE_SOMEBODY_ELSE => MailContentSignGroup.DECEPTION,

            _ => MailContentSignGroup.PRESSURE,
        };
    }
}