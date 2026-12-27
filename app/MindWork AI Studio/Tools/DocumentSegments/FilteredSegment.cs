using AIStudio.Tools.Security;

namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// A segment after the prompt injection filter: what a model gets of it, and how the new document tells that something was removed.
/// </summary>
/// <remarks>
/// <para>
/// The filter reads the words alone, see WordsOf: a word in bold would otherwise split an instruction by its tags, and
/// no rule would find it.
/// </para>
/// <para>
/// Each suspicious passage becomes a tag of its own, which the model keeps in its place like any other. Afterward, a
/// notice takes that place, so the rest of the segment gets its new words, and the reader learns where something is
/// missing. The passage itself reaches neither the model nor the new document, whatever the model answers.
/// </para>
/// <para>
/// Invisible characters, such as a zero-width space, are missing for the model, but change nothing else: when the model
/// leaves the words as they are, the segment keeps them.
/// </para>
/// </remarks>
public sealed class FilteredSegment
{
    /// <summary>
    /// The segment with a tag in place of each suspicious passage, and with its invisible characters.
    /// </summary>
    private readonly TaggedText withPassageTags;

    /// <summary>
    /// The numbers of the tags which stand for a suspicious passage.
    /// </summary>
    private readonly HashSet<int> passageIds = [];

    /// <summary>
    /// Creates the segment from what the filter made of its words.
    /// </summary>
    /// <param name="segment">The segment, as the format read it.</param>
    /// <param name="parts">The parts of its words, see WordsOf.</param>
    /// <exception cref="ArgumentException">The parts are not those of the words of the segment.</exception>
    public FilteredSegment(DocumentSegment segment, IReadOnlyList<PromptInjectionTextPart> parts)
    {
        this.Segment = segment;
        if (parts.All(part => part.Kind is PromptInjectionTextPartKind.KEPT))
        {
            this.withPassageTags = segment.Source;
            this.ForModel = segment;
            return;
        }

        var kinds = KindsOf(WordsOf(segment), parts);
        var droppedPairs = PairsWithinPassages(segment.Source, kinds);

        // Numbers behind those of the segment, so that no tag of the format gets a second meaning:
        var nextId = segment.Source.Tokens.Max(token => token.Id) + 1;
        var forDocument = new TaggedTextBuilder();
        var forModel = new TaggedTextBuilder();
        var position = 0;
        foreach (var token in segment.Source.Tokens)
        {
            switch (token.Kind)
            {
                case TaggedTokenKind.TEXT:
                    for (var end = position + token.Text.Length; position < end;)
                    {
                        var kind = kinds[position];
                        var length = LengthOfRun(kinds, position, end);
                        var words = token.Text.Substring(position - end + token.Text.Length, length);
                        if (kind is PromptInjectionTextPartKind.SUSPICIOUS)
                        {
                            // A passage may go on behind a tag, but it gets one notice, where it starts:
                            if (position == 0 || kinds[position - 1] is not PromptInjectionTextPartKind.SUSPICIOUS)
                            {
                                this.passageIds.Add(nextId);
                                forDocument.Tag(TaggedTokenKind.PLACEHOLDER, nextId);
                                forModel.Tag(TaggedTokenKind.PLACEHOLDER, nextId);
                                nextId++;
                            }
                        }
                        else
                        {
                            forDocument.Words(words);
                            if (kind is PromptInjectionTextPartKind.KEPT)
                                forModel.Words(words);
                        }

                        position += length;
                    }

                    break;

                case TaggedTokenKind.PLACEHOLDER:
                    forDocument.Tag(token.Kind, token.Id);
                    forModel.Tag(token.Kind, token.Id);
                    position++;
                    break;

                default:
                    if (!droppedPairs.Contains(token.Id))
                    {
                        forDocument.Tag(token.Kind, token.Id);
                        forModel.Tag(token.Kind, token.Id);
                    }

                    break;
            }
        }

        this.withPassageTags = forDocument.Build();

        // Without the invisible characters, words may read as a tag. As everywhere, such a segment stays out, see TaggedText.HasTagLikeWords:
        var cleaned = forModel.Build();
        this.ForModel = cleaned is { HasLetters: true, HasTagLikeWords: false } ? new(cleaned) : null;
    }

    /// <summary>
    /// The segment, as the format read it.
    /// </summary>
    public DocumentSegment Segment { get; }

    /// <summary>
    /// The segment a model gets, or null when the filter left nothing to work on.
    /// </summary>
    public DocumentSegment? ForModel { get; }

    /// <summary>
    /// Whether the filter found a suspicious passage, in whose place the new document gets a notice.
    /// </summary>
    public bool HasPassages => this.passageIds.Count > 0;

    /// <summary>
    /// The words of a segment, as the prompt injection filter gets them.
    /// </summary>
    /// <remarks>
    /// A pair of tags is only formatting, so its words follow those before it without a gap. A tag of its own, such as
    /// a tab or a line break, separates words like a space.
    /// </remarks>
    /// <param name="segment">The segment, as the format read it.</param>
    public static string WordsOf(DocumentSegment segment) => string.Concat(segment.Source.Tokens.Select(token => token.Kind switch
    {
        TaggedTokenKind.TEXT => token.Text,
        TaggedTokenKind.PLACEHOLDER => " ",

        _ => string.Empty,
    }));

    /// <summary>
    /// Turns what became of the segment for the model into what became of the segment of the document.
    /// </summary>
    /// <param name="outcomeForModel">What became of ForModel; without meaning when that is null.</param>
    /// <param name="notice">The words which take the place of a suspicious passage.</param>
    public SegmentOutcome OutcomeOf(SegmentOutcome outcomeForModel, string notice)
    {
        var withNotices = this.HasPassages ? this.WithNotices(this.withPassageTags, notice) : null;
        if (this.ForModel is null)
            return new(SegmentStatus.FILTERED, null, withNotices);

        if (outcomeForModel is not { Status: SegmentStatus.TRANSFORMED, Text: { } newText })
            return SegmentOutcome.FAILED with { WithNotices = withNotices };

        if (withNotices is null)
            return SegmentOutcome.Transformed(string.Equals(newText, this.ForModel.Key, StringComparison.Ordinal) ? this.Segment.Key : newText);

        // Tags which cannot be read stand for nothing, neither for the format nor here:
        var newWords = TaggedText.TryRead(newText, out var readText, out _)
            ? readText
            : new TaggedTextBuilder().Words(TaggedText.RemoveTags(newText)).Build();

        // Words which stayed as they were keep their invisible characters:
        var transformedText = this.WithNotices(newWords, notice).ToString();
        var isUnchanged = string.Equals(transformedText, this.WithNotices(this.ForModel.Source, notice).ToString(), StringComparison.Ordinal);
        return SegmentOutcome.Transformed(isUnchanged ? withNotices.ToString() : transformedText) with { WithNotices = withNotices };
    }

    /// <summary>
    /// Puts the notice in place of each tag which stands for a passage, and at the end when a model dropped such a tag.
    /// </summary>
    private TaggedText WithNotices(TaggedText text, string notice)
    {
        var builder = new TaggedTextBuilder();
        var missingIds = new HashSet<int>(this.passageIds);
        foreach (var token in text.Tokens)
        {
            if (token.Kind is TaggedTokenKind.TEXT)
                builder.Words(token.Text);
            else if (!this.passageIds.Contains(token.Id))
                builder.Tag(token.Kind, token.Id);
            else if (missingIds.Remove(token.Id))
                builder.Words(notice);
        }

        if (missingIds.Count > 0)
        {
            var endsWithSpace = text.Tokens is [.., { Kind: TaggedTokenKind.TEXT } lastWords] && char.IsWhiteSpace(lastWords.Text[^1]);
            builder.Words(endsWithSpace ? notice : $" {notice}");
        }

        return builder.Build();
    }

    /// <summary>
    /// Tells for each character of the words what the filter made of it.
    /// </summary>
    /// <remarks>
    /// White space at the edges of a passage stays, so that the notice does not stick to the words around it. Passages
    /// with nothing but white space or invisible characters in between are one: two notices in a row tell nothing more.
    /// </remarks>
    private static PromptInjectionTextPartKind[] KindsOf(string words, IReadOnlyList<PromptInjectionTextPart> parts)
    {
        if (parts.Sum(part => part.Text.Length) != words.Length)
            throw new ArgumentException("The parts are not those of the words of the segment.", nameof(parts));

        var kinds = new PromptInjectionTextPartKind[words.Length];
        var position = 0;
        var gapStart = -1;
        foreach (var (kind, text) in parts)
        {
            kinds.AsSpan(position, text.Length).Fill(kind is PromptInjectionTextPartKind.SUSPICIOUS ? PromptInjectionTextPartKind.KEPT : kind);
            if (kind is PromptInjectionTextPartKind.SUSPICIOUS && !string.IsNullOrWhiteSpace(text))
            {
                var start = position + text.Length - text.TrimStart().Length;
                var end = position + text.TrimEnd().Length;
                var followsPassage = gapStart >= 0 && Enumerable.Range(gapStart, start - gapStart).All(index => char.IsWhiteSpace(words[index]) || kinds[index] is PromptInjectionTextPartKind.INVISIBLE);
                kinds.AsSpan(followsPassage ? gapStart..end : start..end).Fill(PromptInjectionTextPartKind.SUSPICIOUS);
                gapStart = end;
            }

            position += text.Length;
        }

        return kinds;
    }

    private static int LengthOfRun(PromptInjectionTextPartKind[] kinds, int start, int end)
    {
        var position = start + 1;
        while (position < end && kinds[position] == kinds[start])
            position++;

        return position - start;
    }

    /// <summary>
    /// Finds the pairs whose words all belong to suspicious passages, e.g., the link of a phishing text.
    /// </summary>
    /// <remarks>
    /// Such a pair goes with its words: a notice must not lead to the address the passage wanted the reader to open. A
    /// pair which holds a tag of its own stays, so that no picture or footnote gets lost.
    /// </remarks>
    private static HashSet<int> PairsWithinPassages(TaggedText source, PromptInjectionTextPartKind[] kinds)
    {
        var pairsWithPassage = new HashSet<int>();
        var pairsWithRest = new HashSet<int>();
        var openPairs = new List<int>();
        var position = 0;
        foreach (var token in source.Tokens)
        {
            switch (token.Kind)
            {
                case TaggedTokenKind.OPEN:
                    openPairs.Add(token.Id);
                    break;

                case TaggedTokenKind.CLOSE:
                    openPairs.Remove(token.Id);
                    break;

                case TaggedTokenKind.PLACEHOLDER:
                    pairsWithRest.UnionWith(openPairs);
                    position++;
                    break;

                case TaggedTokenKind.TEXT:
                    foreach (var character in token.Text)
                    {
                        if (kinds[position] is PromptInjectionTextPartKind.SUSPICIOUS)
                            pairsWithPassage.UnionWith(openPairs);
                        else if (kinds[position] is PromptInjectionTextPartKind.KEPT && !char.IsWhiteSpace(character))
                            pairsWithRest.UnionWith(openPairs);

                        position++;
                    }

                    break;
            }
        }

        pairsWithPassage.ExceptWith(pairsWithRest);
        return pairsWithPassage;
    }
}