using DocumentFormat.OpenXml;

using Markdig.Syntax;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Converts the lists of Markdown into numbered paragraphs of a Word document.
/// </summary>
/// <remarks>
/// A list takes the paragraph style and the numbering of the template when the template has one of its kind, e.g.,
/// the bullets of the organization, see LookOf. Otherwise, WordNumbering adds a numbering of its own.
/// </remarks>
/// <param name="styles">The styles of the template.</param>
/// <param name="numbering">The numbering of the lists.</param>
internal sealed class MarkdownWordLists(WordStyles styles, WordNumbering numbering)
{
    /// <summary>
    /// Adds a list, and the lists its items hold one level further in.
    /// </summary>
    /// <remarks>
    /// The first paragraph of an item carries the bullet or number. Further paragraphs of the item
    /// carry none, even when their style brings one along, and start where the text of the first one
    /// does. Other blocks, such as code, stand as they would outside the list.
    ///
    /// When a style brings its numbering along, Word lets the indentation of the style win over the
    /// one of the numbering, but not when the paragraph names the numbering itself, as the items here
    /// do. So the items of the first level take the indentation of their style directly, and look
    /// like the lists of the template. Deeper levels move in as the numbering says, as they do when
    /// somebody indents an item in the template.
    /// </remarks>
    /// <param name="list">The list.</param>
    /// <param name="elements">The paragraphs and tables of the document so far.</param>
    /// <param name="level">The level of the list, 0 for a list which no other list holds.</param>
    /// <param name="blocks">Converts the paragraphs and the other blocks of the items.</param>
    public void Add(ListBlock list, List<OpenXmlElement> elements, int level, MarkdownWordConverter blocks)
    {
        level = Math.Min(level, WordNumbering.LEVELS - 1);
        var look = this.LookOf(list.IsOrdered);
        var instance = numbering.InstanceFor(list.IsOrdered, WordNumbers.Read(list.OrderedStart) ?? 1, level, look.TemplateInstance);
        var styleIndentation = look.TemplateInstance is not null && level is 0 ? styles.IndentationOf(look.StyleId) : null;
        var textIndentation = styleIndentation is null ? numbering.TextIndentationOf(instance, level) : WordNumbering.LeftOf(styleIndentation) ?? 0;
        foreach (var item in list.OfType<ListItemBlock>())
        {
            var isFirstBlock = true;
            foreach (var child in item)
            {
                switch (child)
                {
                    case ListBlock innerList:
                        this.Add(innerList, elements, level + 1, blocks);
                        break;

                    case ParagraphBlock paragraphBlock:
                        var paragraph = blocks.ParagraphOf(paragraphBlock.Inline, look.StyleId);
                        var properties = paragraph.ParagraphProperties!;
                        if (isFirstBlock)
                        {
                            properties.NumberingProperties = new W.NumberingProperties
                            {
                                NumberingLevelReference = new W.NumberingLevelReference { Val = level },
                                NumberingId = new W.NumberingId { Val = instance },
                            };

                            if (styleIndentation is not null)
                                properties.Indentation = (W.Indentation)styleIndentation.CloneNode(true);
                        }
                        else
                        {
                            // The instance 0 stands for no numbering at all, and without the hanging
                            // indentation of the style, the first line starts with the others:
                            properties.NumberingProperties = new W.NumberingProperties { NumberingId = new W.NumberingId { Val = 0 } };
                            properties.Indentation = new W.Indentation { Left = WordNumbers.Write(textIndentation), Hanging = "0" };
                        }

                        elements.Add(paragraph);
                        break;

                    default:
                        blocks.AddBlock(child, elements);
                        break;
                }

                isFirstBlock = false;
            }
        }
    }

    /// <summary>
    /// Returns the paragraph style and the numbering of the template which a list takes.
    /// </summary>
    /// <remarks>
    /// Word keeps dedicated styles for lists, "List Bullet" and "List Number", and many templates
    /// give "List Paragraph" the bullets of the organization. A list takes the first of these styles
    /// whose numbering is of its kind, together with that numbering. Without one, it takes "List
    /// Paragraph" and a numbering of its own.
    /// </remarks>
    /// <param name="isOrdered">Whether the list counts its items rather than marking them with bullets.</param>
    /// <returns>The ID of the paragraph style, and the numbering instance of the template; null for a numbering of its own.</returns>
    private WordListLook LookOf(bool isOrdered)
    {
        if (styles.DedicatedListStyleOf(isOrdered) is { } dedicatedStyle && styles.NumberingOf(dedicatedStyle) is { } dedicatedInstance && numbering.IsOfKind(dedicatedInstance, isOrdered))
            return new(dedicatedStyle, dedicatedInstance);

        var listParagraph = styles.ListParagraph;
        int? templateInstance = styles.NumberingOf(listParagraph) is { } instance && numbering.IsOfKind(instance, isOrdered) ? instance : null;
        return new(listParagraph, templateInstance);
    }
}