using System.Text;
using System.Text.Json;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// The arguments with which the model picks the mails to change: by their ids, or by the conditions of Search Mails.
/// </summary>
/// <remarks>
/// Both at once would leave open which of them counts, and neither would mean the whole mailbox. The tools refuse
/// both, since a wrong guess here changes real mails.
/// </remarks>
internal static class MailChangeArguments
{
    public const string MAIL_IDS_ARGUMENT = "mail_ids";

    /// <summary>
    /// How many mails the model can name one by one. For more, there are the conditions.
    /// </summary>
    public const int MAX_MAIL_IDS = 25;

    private const string WHEN_LEFT_OUT = "to change every mail which meets the conditions";

    /// <param name="builder">The schema of the tool.</param>
    extension(ToolParameterSchemaBuilder builder)
    {
        /// <summary>
        /// Adds the argument which names the mails one by one.
        /// </summary>
        /// <returns>The schema, for further arguments.</returns>
        public ToolParameterSchemaBuilder AddMailIds() => builder
            .OptionalStringArray(MAIL_IDS_ARGUMENT, $"Optional: exactly these mails change, each given by its mail_id as results of search_mails show it. At most {MAX_MAIL_IDS}. Cannot be combined with conditions such as {MailToolArguments.FROM_ARGUMENT} or {MailToolArguments.FOLDER_ARGUMENT}. Leave it out {WHEN_LEFT_OUT}.");

        /// <summary>
        /// Adds the argument which names the mailbox, for a tool which works in a single one per call, see ReadSingleMailbox.
        /// </summary>
        /// <param name="action">What the tool does in the mailbox, e.g., "move mails in".</param>
        /// <param name="mailboxIds">The IDs the model may pass, or none while no mailboxes are known.</param>
        /// <returns>The schema, for further arguments.</returns>
        public ToolParameterSchemaBuilder AddSingleMailbox(string action, params string[] mailboxIds) => builder
            .OptionalStringArray(MailToolArguments.MAILBOX_IDS_ARGUMENT, $"The ID of the one mailbox to {action}, out of those listed in the description of this tool. Required with conditions when there are several mailboxes. Can be left out with {MAIL_IDS_ARGUMENT}.", mailboxIds);
    }

    /// <summary>
    /// Puts the mailboxes behind the description of a tool.
    /// </summary>
    /// <param name="description">What the tool does.</param>
    /// <param name="mailboxes">The mailboxes it offers.</param>
    public static string DescribeMailboxes(string description, IReadOnlyList<DataSourceMailbox> mailboxes)
    {
        var text = new StringBuilder(description);
        text.AppendLineLF();
        text.AppendLineLF();
        text.AppendLineLF($"The mailboxes whose mails you may change, by the ID to pass in {MailToolArguments.MAILBOX_IDS_ARGUMENT}:");
        foreach (var mailbox in mailboxes)
            text.AppendLineLF($"- id={mailbox.Id}, name='{mailbox.Name}'");

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Reads which mails the model named one by one.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The ids, each once, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is wrong, with a message for the model to correct it by.</exception>
    public static IReadOnlyList<string>? ReadMailIds(JsonElement arguments)
    {
        var expectation = $"a list of 1 to {MAX_MAIL_IDS} strings";
        if (ToolArgumentReader.ReadOptionalValues(arguments, MAIL_IDS_ARGUMENT, WHEN_LEFT_OUT, expectation) is not { } values)
            return null;

        if (values.Count is 0 or > MAX_MAIL_IDS)
            throw new ArgumentException($"Argument '{MAIL_IDS_ARGUMENT}' must be {expectation}, but held {values.Count}. Leave it out {WHEN_LEFT_OUT}.");

        return values
            .Select(value => MailToolArguments.ParseMailId($"Every value of argument '{MAIL_IDS_ARGUMENT}'", ToolArgumentReader.TryGetText(value, out var text) ? text.Trim() : ToolArgumentReader.Echo(value)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Reads the conditions, unless the model named the mails one by one.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="mailIds">The mails the model named, or null.</param>
    /// <param name="timeZone">The time zone of the user, in which dates without an offset are read.</param>
    /// <returns>The conditions; at least one, unless the model named the mails.</returns>
    /// <exception cref="ArgumentException">A condition is wrong, or there are both mails and conditions, or neither.</exception>
    public static MailConditions ReadConditions(JsonElement arguments, IReadOnlyList<string>? mailIds, TimeZoneInfo timeZone)
    {
        var conditions = MailToolArguments.ReadConditions(arguments, timeZone);
        var hasConditions = conditions.Filter.HasConditions || conditions.NamesFolder;
        return (mailIds, hasConditions) switch
        {
            (not null, true) => throw new ArgumentException($"Argument '{MAIL_IDS_ARGUMENT}' cannot be combined with conditions, but both were given. Leave out '{MAIL_IDS_ARGUMENT}' to change every mail which meets the conditions, or leave out the conditions to change exactly the mails named."),
            (null, false) => throw new ArgumentException($"Either '{MAIL_IDS_ARGUMENT}' or at least one condition such as '{MailToolArguments.FROM_ARGUMENT}' or '{MailToolArguments.FOLDER_ARGUMENT}' is required, but both were left out."),
            _ => conditions,
        };
    }

    /// <summary>
    /// Reads in which mailboxes to look for the mails, for a tool which takes them into a folder. Conditions pick mails in a single mailbox only.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="mailIds">The mails the model named, or null. They tell the mailbox themselves, so several ones may be looked into.</param>
    /// <param name="offeredMailboxes">The mailboxes the model may change, in the order they are offered.</param>
    /// <param name="reason">Why it has to be a single one, as a sentence for the model.</param>
    /// <returns>The mailboxes.</returns>
    /// <exception cref="ArgumentException">The argument is wrong, or conditions would pick mails in several mailboxes.</exception>
    public static IReadOnlyList<DataSourceMailbox> ReadSingleMailbox(JsonElement arguments, IReadOnlyList<string>? mailIds, IReadOnlyList<DataSourceMailbox> offeredMailboxes, string reason)
    {
        var requestedIds = ToolArgumentReader.ReadOptionalChoices(arguments, MailToolArguments.MAILBOX_IDS_ARGUMENT, offeredMailboxes.Select(mailbox => mailbox.Id).ToList(), $"only with '{MAIL_IDS_ARGUMENT}'");
        var mailboxes = requestedIds is null ? offeredMailboxes : offeredMailboxes.Where(mailbox => requestedIds.Contains(mailbox.Id, StringComparer.Ordinal)).ToList();
        return mailIds is null && mailboxes.Count > 1
            ? throw new ArgumentException($"Argument '{MailToolArguments.MAILBOX_IDS_ARGUMENT}' must name exactly one mailbox when conditions pick the mails, but the call is about {mailboxes.Count}. {reason}")
            : mailboxes;
    }
}