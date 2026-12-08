using System.Text;

using AIStudio.Chat;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Puts the reflection folder of a preparation together: all confirmed work states, the open questions, the material,
/// the stories from other perspectives, and, if the person likes, the conversations of the steps.
/// </summary>
/// <remarks>
/// No model takes part. The person confirmed every work state word for word, so the folder repeats them word for word
/// instead of having a model rewrite them. A step without a confirmed work state is named, not filled. Personal
/// disclosures stay out unless the person includes them, and so does the conversation of a step which may contain
/// some: the folder is meant to be passed on. Every line ends with LF, on every system.
/// </remarks>
public static class BflReflectionFolder
{
    private static string TB(string fallbackEN) => Tools.PluginSystem.I18N.I.T(fallbackEN, typeof(BflReflectionFolder).Namespace, nameof(BflReflectionFolder));

    private static string TA(string fallbackEN) => Tools.PluginSystem.I18N.I.TA(fallbackEN, typeof(BflReflectionFolder).Namespace, nameof(BflReflectionFolder));

    /// <summary>
    /// The key of the section of every step which holds its open points; the folder gathers them in one place.
    /// </summary>
    private const string OPEN_POINTS_KEY = "OPEN_POINTS";

    /// <summary>
    /// Puts the reflection folder together.
    /// </summary>
    /// <param name="input">What the folder is put together from.</param>
    /// <returns>The folder, in Markdown.</returns>
    public static string Build(BflReflectionFolderInput input)
    {
        var text = new StringBuilder();
        text.Append("# ").Append(Markdown.EscapeInlineText(BflResultKind.REFLECTION_FOLDER.Title)).Append(": ").AppendLineLF(Markdown.EscapeInlineText(input.ProjectName));

        foreach (var step in BflStep.All)
            AppendStep(text, step, input);

        AppendOpenPoints(text, input);
        AppendMaterials(text, input);
        AppendStories(text, input);
        if (input.Conversations.Count > 0)
            AppendConversations(text, input);

        return text.ToString().TrimEnd() + "\n";
    }

    /// <summary>
    /// Gets the messages of a conversation as the person saw them.
    /// </summary>
    /// <remarks>
    /// Hidden messages stay out, such as the request with which the lab opens a conversation, and so does everything
    /// but text.
    /// </remarks>
    /// <param name="thread">The conversation.</param>
    /// <returns>The visible messages with text, in their order.</returns>
    public static IReadOnlyList<BflConversationMessage> MessagesOf(ChatThread thread) =>
    [
        .. thread.Blocks
            .Where(block => !block.HideFromUser && block.Role is ChatRole.USER or ChatRole.AI)
            .Select(block => block.Content is ContentText { Text: var messageText } && !string.IsNullOrWhiteSpace(messageText) ? new BflConversationMessage(block.Role is ChatRole.USER, messageText.Trim()) : null)
            .OfType<BflConversationMessage>()
    ];

    /// <summary>
    /// Tells whether a step may hold personal disclosures, in its work state or in its form, so that its conversation
    /// may contain them too.
    /// </summary>
    /// <param name="step">The step.</param>
    public static bool MayHoldPersonalDisclosures(BflStep step) => BflWorkStateSections.ForStep(step).Any(section => section.IsPersonalDisclosure) || BflFieldCatalog.ForStep(step).Any(field => field.IsPersonalDisclosure);

    /// <summary>
    /// Appends the confirmed work state of a step, without its open points.
    /// </summary>
    /// <param name="text">The folder so far.</param>
    /// <param name="step">The step.</param>
    /// <param name="input">What the folder is put together from.</param>
    private static void AppendStep(StringBuilder text, BflStep step, BflReflectionFolderInput input)
    {
        text.AppendLineLF().Append("## ").AppendLineLF(Markdown.EscapeInlineText(step.Title)).AppendLineLF();
        if (input.WorkStates.GetValueOrDefault(step)?.Confirmed is not { } confirmed)
        {
            text.Append('_').Append(Markdown.EscapeInlineText(TB("No confirmed work state."))).AppendLineLF("_");
            return;
        }

        var confirmedAt = confirmed.ConfirmedAtUtc.ToLocalTime().ToString("d", input.Culture);
        text.Append('_').Append(Markdown.EscapeInlineText(string.Format(input.Culture, TB("Version {0}, confirmed on {1}."), confirmed.Revision, confirmedAt))).AppendLineLF("_");
        var notice = BflStaleness.Of(step, input.WorkStates, input.Forms) switch
        {
            BflWorkStateStatus.OUTDATED => TB("An earlier step changed after this confirmation."),
            BflWorkStateStatus.DETAILS_CHANGED => TB("The details of this step changed after this confirmation."),
            _ => string.Empty
        };

        if (notice.Length > 0)
            text.AppendLineLF().Append('_').Append(Markdown.EscapeInlineText(notice)).AppendLineLF("_");

        foreach (var section in BflWorkStateSections.ForStep(step))
        {
            if (section.Key is OPEN_POINTS_KEY || section.IsPersonalDisclosure && !input.IncludePersonalDisclosures || !confirmed.Sections.TryGetValue(section.Key, out var sectionText) || string.IsNullOrWhiteSpace(sectionText))
                continue;

            text.AppendLineLF().Append("### ").AppendLineLF(Markdown.EscapeInlineText(section.Title)).AppendLineLF().AppendLineLF(WithLineBreaks(sectionText));
        }
    }

    /// <summary>
    /// Appends the open points of all confirmed work states, by their steps.
    /// </summary>
    /// <param name="text">The folder so far.</param>
    /// <param name="input">What the folder is put together from.</param>
    private static void AppendOpenPoints(StringBuilder text, BflReflectionFolderInput input)
    {
        text.AppendLineLF().Append("## ").AppendLineLF(Markdown.EscapeInlineText(TB("Open questions"))).AppendLineLF();
        var any = false;
        foreach (var step in BflStep.All)
        {
            if (input.WorkStates.GetValueOrDefault(step)?.Confirmed?.Sections.GetValueOrDefault(OPEN_POINTS_KEY) is not { } openPoints || string.IsNullOrWhiteSpace(openPoints))
                continue;

            any = true;
            text.Append("### ").AppendLineLF(Markdown.EscapeInlineText(step.Title)).AppendLineLF().AppendLineLF(WithLineBreaks(openPoints)).AppendLineLF();
        }

        if (!any)
            text.Append('_').Append(Markdown.EscapeInlineText(TB("No confirmed work state names open questions."))).AppendLineLF("_");
    }

    /// <summary>
    /// Appends the list of the material.
    /// </summary>
    /// <param name="text">The folder so far.</param>
    /// <param name="input">What the folder is put together from.</param>
    private static void AppendMaterials(StringBuilder text, BflReflectionFolderInput input)
    {
        text.AppendLineLF().Append("## ").AppendLineLF(Markdown.EscapeInlineText(TB("Material"))).AppendLineLF();
        if (input.Materials.Count is 0)
        {
            text.Append('_').Append(Markdown.EscapeInlineText(TB("No material was added."))).AppendLineLF("_");
            return;
        }

        foreach (var material in input.Materials.OrderBy(material => material.AddedAtUtc))
            text.Append("- ").Append(Markdown.EscapeInlineText(material.Name)).Append(" (").Append(Markdown.EscapeInlineText(KindName(material.Kind))).AppendLineLF(")");
    }

    /// <summary>
    /// Appends the stories of the window "Another reality" in the order the person read them, unless there are none.
    /// Without personal disclosures, only how many of each kind the person read goes into the folder.
    /// </summary>
    /// <remarks>
    /// The perspectives the person chose may tell something about the person, and so may the stories written for them.
    /// The links, the search queries, and the pages the search opened stay out, since they may name the event.
    /// </remarks>
    /// <param name="text">The folder so far.</param>
    /// <param name="input">What the folder is put together from.</param>
    private static void AppendStories(StringBuilder text, BflReflectionFolderInput input)
    {
        if (input.Stories is { Stories.Count: 0 })
            return;

        text.AppendLineLF().Append("## ").AppendLineLF(Markdown.EscapeInlineText(TB("Stories from other perspectives"))).AppendLineLF();
        if (input.Stories is not { } stories)
        {
            text.Append('_').Append(Markdown.EscapeInlineText(TB("AI Studio could not read the stories."))).AppendLineLF("_");
            return;
        }

        var summaries = stories.Stories.Count(story => story.Kind is BflStoryKind.LITERATURE);
        AppendItem(text, TB("Summaries of published texts"), summaries.ToString(input.Culture));
        AppendItem(text, TB("Fictional, AI-generated scenes"), (stories.Stories.Count - summaries).ToString(input.Culture));
        if (!input.IncludePersonalDisclosures)
        {
            text.AppendLineLF().Append('_').Append(Markdown.EscapeInlineText(TB("The stories themselves are left out, as they may contain personal disclosures."))).AppendLineLF("_");
            return;
        }

        foreach (var story in stories.Stories.OrderBy(story => story.CreatedAtUtc))
        {
            text.AppendLineLF().Append("### ").AppendLineLF(Markdown.EscapeInlineText(story.Kind.Label)).AppendLineLF();
            AppendItem(text, TB("Perspective"), story.Perspective);
            if (story.Kind is BflStoryKind.LITERATURE)
                AppendItem(text, TB("Source"), $"{story.Author.Trim()}: {story.Work.Trim()}");
            else if (story.SearchOutcome is BflStorySearchOutcome.NO_VERIFIED_SOURCE)
                AppendItem(text, TB("Web search"), TB("found no text from this perspective whose source the lab could check"));

            text.AppendLineLF().AppendLineLF(WithLineBreaks(story.Text));
        }
    }

    /// <summary>
    /// Appends a line of a list with a label in bold.
    /// </summary>
    /// <param name="text">The folder so far.</param>
    /// <param name="label">The label.</param>
    /// <param name="value">The value, in one line.</param>
    private static void AppendItem(StringBuilder text, string label, string value) => text.Append("- **").Append(Markdown.EscapeInlineText(label)).Append(":** ").AppendLineLF(Markdown.EscapeInlineText(value.Trim().ReplaceLineEndings(" ")));

    /// <summary>
    /// Appends the conversations of the steps as an appendix.
    /// </summary>
    /// <param name="text">The folder so far.</param>
    /// <param name="input">What the folder is put together from.</param>
    private static void AppendConversations(StringBuilder text, BflReflectionFolderInput input)
    {
        text.AppendLineLF().Append("## ").AppendLineLF(Markdown.EscapeInlineText(TB("Appendix: the conversations"))).AppendLineLF();
        foreach (var step in BflStep.All)
        {
            if (!input.Conversations.TryGetValue(step, out var messages) || messages.Count is 0)
                continue;

            text.Append("### ").AppendLineLF(Markdown.EscapeInlineText(step.Title)).AppendLineLF();
            if (!input.IncludePersonalDisclosures && MayHoldPersonalDisclosures(step))
            {
                text.Append('_').Append(Markdown.EscapeInlineText(TB("Left out, as it may contain personal disclosures."))).AppendLineLF("_").AppendLineLF();
                continue;
            }

            foreach (var message in messages)
            {
                var speaker = message.IsFromPerson ? TA("You") : TB("Lab");
                text.Append("**").Append(Markdown.EscapeInlineText(speaker)).AppendLineLF(":**").AppendLineLF().AppendLineLF(WithLineBreaks(message.Text)).AppendLineLF();
            }
        }
    }

    /// <summary>
    /// Gets a text which the person or a model wrote, trimmed and with LF line breaks.
    /// </summary>
    /// <remarks>
    /// A model may answer with CR LF; without this, the folder would mix two kinds of line breaks.
    /// </remarks>
    /// <param name="text">The text.</param>
    private static string WithLineBreaks(string text) => text.Trim().ReplaceLineEndings("\n");

    /// <summary>
    /// Gets the name of a kind of material.
    /// </summary>
    /// <param name="kind">The kind of material.</param>
    private static string KindName(BflMaterialKind kind) => kind switch
    {
        BflMaterialKind.DOCUMENT => TB("Document"),
        BflMaterialKind.RECORDING => TB("Recording"),
        BflMaterialKind.IMAGE => TB("Image"),
        _ => TB("Material")
    };
}