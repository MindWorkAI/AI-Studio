using System.Globalization;
using System.Text;

using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.PowerPoint;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Assistants.SlideBuilder;

/// <summary>
/// The part of the Slide Assistant which works with PowerPoint: the template, the slides the model
/// plans for its layouts, and the file written from them.
/// </summary>
public partial class SlideAssistant
{
    /// <summary>
    /// The layouts of a plain presentation, which the model plans with when no template was chosen.
    /// </summary>
    private static readonly PresentationTemplate DEFAULT_CATALOG = PresentationTemplate.CreateDefault();

    /// <summary>
    /// How many issues the repair request names at most.
    /// </summary>
    /// <remarks>
    /// A model handed fifty issues fixes the first few and loses track of the rest; a dozen names
    /// what is wrong in kind, and the model finds the like on its own.
    /// </remarks>
    private const int MAX_REPORTED_ISSUES = 12;

    /// <summary>
    /// The ID of the chosen document template; empty for none.
    /// </summary>
    private string templateId = string.Empty;

    /// <summary>
    /// The file of the chosen template, as LoadTemplate read it; empty for none, and for an ID which names no
    /// PowerPoint template.
    /// </summary>
    private string templatePath = string.Empty;

    private string footerText = string.Empty;
    private bool keepEmptyPicturePlaceholders;
    private string? variantLabel;
    private PresentationTemplate? template;

    /// <summary>
    /// Why the chosen template was not read, when its XML would not fit into the memory of this computer; null otherwise.
    /// </summary>
    private DocumentTooLargeException? tooLargeTemplate;

    private SlideDeckSpec? slideDeck;
    private bool isWritingPresentation;

    /// <summary>
    /// Whether the options of the template are open: its color variant, the footer, and its slides.
    /// </summary>
    private bool advancedOptionsExpanded;

    /// <summary>
    /// What the user chose for each slide of the template, by its number.
    /// </summary>
    private List<TemplateSlideUse> templateSlideUses = [];

    /// <summary>
    /// The name of the layout the user chose for each kind of slide; a kind left to the LLM is missing.
    /// </summary>
    /// <remarks>
    /// Names stay when the user chooses another template, so that they apply again once a template
    /// with these layouts is back. A name the current template does not have counts as no choice.
    /// </remarks>
    private readonly Dictionary<LayoutPurpose, string> layoutNames = new();

    /// <summary>
    /// The answer the slide deck was read from, which the session keeps to restore the deck.
    /// </summary>
    private string slideDeckAnswer = string.Empty;

    /// <summary>
    /// The template the slide deck was planned for; empty when it was planned without one.
    /// </summary>
    private string slideDeckTemplatePath = string.Empty;

    /// <summary>
    /// The pictures the slide deck may use, by the numbers the model gave them: every picture for the
    /// slides, and those of the library which the deck uses, not the thousands it was offered.
    /// </summary>
    private readonly Dictionary<int, string> slideDeckPicturePaths = new();

    /// <summary>
    /// The numbers of the pictures in slideDeckPicturePaths which are icons.
    /// </summary>
    private readonly HashSet<int> slideDeckIconNumbers = [];

    /// <summary>
    /// What the slide deck was planned on: the layouts and template slides it uses, as the model read them.
    /// </summary>
    /// <remarks>
    /// The template may change before the user saves the presentation, see SlideDeckSpecValidator.StillFits.
    /// </remarks>
    private readonly Dictionary<string, string> slideDeckBasis = new(StringComparer.Ordinal);

    /// <summary>
    /// The placeholders of AI Studio whose values the planning under way asks for, while the system prompt is written for it.
    /// </summary>
    private IReadOnlyList<TemplatePlaceholder> planningPlaceholders = [];

    private static readonly AssistantSessionStateKey<string> TEMPLATE_ID_STATE_KEY = new(nameof(templateId));
    private static readonly AssistantSessionStateKey<string> FOOTER_TEXT_STATE_KEY = new(nameof(footerText));
    private static readonly AssistantSessionStateKey<bool> KEEP_EMPTY_PICTURE_PLACEHOLDERS_STATE_KEY = new(nameof(keepEmptyPicturePlaceholders));
    private static readonly AssistantSessionStateKey<string> VARIANT_LABEL_STATE_KEY = new(nameof(variantLabel));
    private static readonly AssistantSessionStateKey<bool> ADVANCED_OPTIONS_EXPANDED_STATE_KEY = new(nameof(advancedOptionsExpanded));
    private static readonly AssistantSessionStateKey<List<TemplateSlideUse>> TEMPLATE_SLIDE_USES_STATE_KEY = new(nameof(templateSlideUses));
    private static readonly AssistantSessionStateKey<Dictionary<LayoutPurpose, string>> LAYOUT_NAMES_STATE_KEY = new(nameof(layoutNames));
    private static readonly AssistantSessionStateKey<string> SLIDE_DECK_ANSWER_STATE_KEY = new(nameof(slideDeckAnswer));
    private static readonly AssistantSessionStateKey<string> SLIDE_DECK_TEMPLATE_PATH_STATE_KEY = new(nameof(slideDeckTemplatePath));
    private static readonly AssistantSessionStateKey<Dictionary<int, string>> SLIDE_DECK_PICTURE_PATHS_STATE_KEY = new(nameof(slideDeckPicturePaths));
    private static readonly AssistantSessionStateKey<HashSet<int>> SLIDE_DECK_ICON_NUMBERS_STATE_KEY = new(nameof(slideDeckIconNumbers));
    private static readonly AssistantSessionStateKey<Dictionary<string, string>> SLIDE_DECK_BASIS_STATE_KEY = new(nameof(slideDeckBasis));

    /// <summary>
    /// The layouts the model plans with: those of the chosen template, or those of a plain presentation.
    /// </summary>
    private PresentationTemplate Catalog => this.template ?? DEFAULT_CATALOG;

    /// <summary>
    /// Whether the organization locked the layouts for kinds of slides.
    /// </summary>
    /// <remarks>
    /// Like the template, the layouts are a preselection, so a lock binds only while preselection is enabled.
    /// </remarks>
    private bool AreLayoutsLocked => this.SettingsManager.ConfigurationData.SlideBuilder.PreselectOptions && ManagedConfiguration.TryGet(x => x.SlideBuilder, x => x.PreselectedLayouts, out var meta) && meta.IsLocked;

    /// <summary>
    /// Whether the organization locked what the presentation does with the slides of the template.
    /// </summary>
    /// <remarks>
    /// The lock binds only for the preselected template, whose slides the choices number. For any
    /// other template, the user chooses freely.
    /// </remarks>
    private bool AreTemplateSlideUsesLocked => this.IsPreselectedTemplate && ManagedConfiguration.TryGet(x => x.SlideBuilder, x => x.PreselectedTemplateSlideUses, out var meta) && meta.IsLocked;

    /// <summary>
    /// Whether preselection is enabled and the chosen template is the preselected one.
    /// </summary>
    private bool IsPreselectedTemplate => this.SettingsManager.ConfigurationData.SlideBuilder.PreselectOptions && this.template is not null && string.Equals(this.templateId, this.SettingsManager.ConfigurationData.SlideBuilder.PreselectedDocumentTemplate, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What the user chose for the slides of the template, as the model and the check of its answer see it; empty without a template.
    /// </summary>
    private IReadOnlyList<TemplateSlideUse> ChosenTemplateSlideUses => this.template is null ? [] : this.templateSlideUses.ToList();

    private bool HasChosenTemplateSlides => this.template is not null && this.templateSlideUses.Any(use => use is not TemplateSlideUse.OMIT);

    /// <summary>
    /// The layouts the user chose for kinds of slides, as the current template offers them; none without a template.
    /// </summary>
    private ChosenLayouts ChosenLayoutsOfTemplate => this.template is null ? ChosenLayouts.NONE : ChosenLayouts.Of(this.template, this.layoutNames);

    /// <summary>
    /// How many slides the user asked for, or 0 when the model may choose.
    /// </summary>
    /// <remarks>
    /// A number of slides wins over a duration. A duration means one slide per one and a half
    /// minutes, as the form has always counted it.
    /// </remarks>
    private int ExpectedSlideCount => this.numberOfSheets > 0
        ? this.numberOfSheets
        : (int)Math.Round(this.timeSpecification / 1.5);

    private bool PlannedForCurrentTemplate => this.template is not null && this.slideDeckTemplatePath.Length > 0 && string.Equals(this.slideDeckTemplatePath, this.templatePath, StringComparison.Ordinal);

    private bool CanCreatePresentation => this.slideDeck is not null && this.PlannedForCurrentTemplate && !this.isWritingPresentation && !this.IsProcessing;

    private string CreatePresentationTooltip
    {
        get
        {
            if (this.slideDeck is null)
                return TA("Please plan the slides first.");

            if (this.template is null)
                return TA("Please choose a PowerPoint template to create a file from the slides.");

            if (!this.PlannedForCurrentTemplate)
                return TA("The slides were planned for another template. Please plan them again.");

            return TA("Creates a PowerPoint file in the design of your template.");
        }
    }

    /// <summary>
    /// Reads the layouts of the chosen template.
    /// </summary>
    /// <remarks>
    /// A template which cannot be read leaves no template at all. The form then says why, and
    /// nothing is planned for layouts nobody can write. The file is the one the document template
    /// names now; whatever the assistant plans and writes uses this file until it reads again.
    /// </remarks>
    private void LoadTemplate()
    {
        this.template = null;
        this.tooLargeTemplate = null;
        this.templatePath = this.SettingsManager.ConfigurationData.DocumentTemplates.FindServing(FileTypes.POWER_POINT_TEMPLATE, this.templateId)?.FilePath ?? string.Empty;
        if (string.IsNullOrWhiteSpace(this.templatePath))
            return;

        if (!File.Exists(this.templatePath))
        {
            this.Logger.LogWarning("The PowerPoint template '{TemplatePath}' does not exist.", this.templatePath);
            return;
        }

        try
        {
            this.template = PresentationTemplate.ReadFile(this.templatePath, this.Logger);
        }
        catch (DocumentTooLargeException e)
        {
            this.Logger.LogWarning("The PowerPoint template '{TemplatePath}' does not fit into the memory of this computer: {Reason}", this.templatePath, e.Message);
            this.tooLargeTemplate = e;
            return;
        }
        catch (Exception e)
        {
            this.Logger.LogWarning(e, "The PowerPoint template '{TemplatePath}' cannot be read.", this.templatePath);
            return;
        }

        this.FitChoicesToTemplate();
    }

    /// <summary>
    /// Fits the color variant and the choices for the slides to the loaded template.
    /// </summary>
    /// <remarks>
    /// A variant of another template means nothing for this one, nor do choices for its slides.
    /// </remarks>
    private void FitChoicesToTemplate()
    {
        if (this.template is null)
            return;

        if (this.variantLabel is null || !this.template.VariantLabels.Contains(this.variantLabel))
            this.variantLabel = this.template.VariantLabels.FirstOrDefault();

        if (this.templateSlideUses.Count != this.template.Slides.Count)
            this.templateSlideUses = DefaultTemplateSlideUsesOf(this.template);
    }

    private async Task OnTemplateChanged(string documentTemplateId)
    {
        this.templateId = documentTemplateId;
        this.templateSlideUses = [];
        this.LoadTemplate();
        this.ApplyPreselectedTemplateSlideUses();
        if (this.Form is not null)
            await this.Form.ValidateAsync();
    }

    /// <summary>
    /// What the presentation does with the slides of a template unless the user says otherwise.
    /// </summary>
    /// <remarks>
    /// The presentation leaves every slide out. A template serves its design first, and the slides
    /// of a file are as often samples and hints as an earlier presentation: whoever wants one of them
    /// in the new presentation says so.
    /// </remarks>
    private static List<TemplateSlideUse> DefaultTemplateSlideUsesOf(PresentationTemplate template) => Enumerable.Repeat(TemplateSlideUse.OMIT, template.Slides.Count).ToList();

    /// <summary>
    /// Applies what the settings preselect for the slides of the template, as long as it is the preselected template.
    /// </summary>
    /// <remarks>
    /// The choices number the slides of the preselected template, so they mean nothing for another
    /// one. A choice which the template cannot follow, e.g., for a slide it lost since, is logged.
    /// </remarks>
    private void ApplyPreselectedTemplateSlideUses()
    {
        if (!this.IsPreselectedTemplate || this.template is null)
            return;

        var choices = this.SettingsManager.ConfigurationData.SlideBuilder.PreselectedTemplateSlideUses;
        this.templateSlideUses = choices.ToTemplateSlideUses(this.template);
        foreach (var (number, use) in choices)
            if (this.templateSlideUses.UseOf(number) != use)
                this.Logger.LogWarning("The PowerPoint template '{TemplatePath}' cannot follow the preselected use '{Use}' of its slide {Number}: it has no such slide, or the slide has no placeholders for content.", this.templatePath, use, number);
    }

    private TemplateSlideUse TemplateSlideUseOf(int number) => this.templateSlideUses.UseOf(number);

    private void SetTemplateSlideUse(int number, TemplateSlideUse use)
    {
        if (number >= 1 && number <= this.templateSlideUses.Count)
            this.templateSlideUses[number - 1] = use;
    }

    private string? ValidateTemplateSlideUse(TemplateSlide slide, TemplateSlideUse use)
    {
        if (use is TemplateSlideUse.EDIT && !slide.IsEditable)
            return TA("The LLM cannot edit this slide, because its layout has no placeholders for content. Please keep it unchanged or leave it out.");

        return null;
    }

    /// <summary>
    /// The name of the layout chosen for a kind of slide, as the form shows it.
    /// </summary>
    /// <returns>The name, or empty when the LLM decides, which it also does when the template has no layout of this name.</returns>
    private string LayoutNameOf(LayoutPurpose purpose) => this.template is not null && this.layoutNames.TryGetValue(purpose, out var name) && this.template.FindFamilyByName(name) is not null ? name : string.Empty;

    private void SetLayoutName(LayoutPurpose purpose, string? name)
    {
        if (string.IsNullOrEmpty(name))
            this.layoutNames.Remove(purpose);
        else
            this.layoutNames[purpose] = name;
    }

    /// <summary>
    /// The rules for the layouts the user chose; empty when the LLM decides every layout.
    /// </summary>
    private string PromptChosenLayouts() => this.ChosenLayoutsOfTemplate.ToPromptRules();

    private string? ValidateTemplate(string documentTemplateId)
    {
        if (string.IsNullOrWhiteSpace(documentTemplateId))
            return null;

        // An ID which names no PowerPoint template counts as no template, and the selection shows it so:
        if (this.templatePath.Length == 0)
            return null;

        if (!File.Exists(this.templatePath))
            return T("The template file cannot be found.");

        if (this.tooLargeTemplate is not null)
            return SlideAssistantTexts.WhyTheTemplateIsTooLarge(this.tooLargeTemplate);

        if (this.template is null)
            return TA("The template cannot be read. Please choose a PowerPoint presentation or template (.pptx, .potx).");

        if (this.template.Families.Count == 0)
            return T("The template has no layouts with room for content.");

        return null;
    }

    /// <summary>
    /// The pictures for the slides, in the order the model numbers them.
    /// </summary>
    private List<FileAttachment> PicturesOfRequest() => this.slidePictures.Where(n => n is { Exists: true, IsImage: true }).ToList();

    /// <summary>
    /// The images of the source material, which the model reads but never places.
    /// </summary>
    private List<FileAttachment> SourceImagesOfRequest() => this.loadedDocumentPaths.Where(n => n is { Exists: true, IsImage: true }).ToList();

    /// <summary>
    /// What the describing model is asked about the attached images: both what a slide could say with a picture, and
    /// what source material holds. One question serves all images, since they go with the same request.
    /// </summary>
    private string BuildImageQuestion()
    {
        var question = new StringBuilder()
            .AppendLineLF("The image belongs to the material of a presentation, either as a picture which one of the slides shows or as a")
            .AppendLineLF("source for their texts. Say in one sentence what a slide with this image would be about. Then give the statements,")
            .Append("names, and numbers in the image which the presentation could use, with their exact values.");

        if (!string.IsNullOrWhiteSpace(this.inputTitle))
            question.AppendLineLF().AppendLineLF().AppendLineLF("# Title of the presentation").Append(this.inputTitle);

        if (!string.IsNullOrWhiteSpace(this.importantAspects))
            question.AppendLineLF().AppendLineLF().AppendLineLF("# Important aspects").Append(this.importantAspects);

        return question.ToString();
    }

    private string PromptPictures()
    {
        var rules = new List<string>();
        if (this.PicturesOfRequest().Count > 0)
            rules.Add("    - PICTURES lists the pictures the presentation must show, by their numbers. Place each of them exactly once, by its number, on a slide with a picture slot whose content it fits.");

        if (this.PromptPictureLibraryRules() is { Length: > 0 } libraryRules)
            rules.Add(libraryRules);

        if (rules.Count == 0)
            rules.Add("    - No pictures for the slides are attached. Leave out \"pictures\" on every slide.");

        if (this.SourceImagesOfRequest().Count > 0)
            rules.Add("    - Images attached as source material are for reading only. Never place them on a slide.");

        return string.Join('\n',rules);
    }

    /// <summary>
    /// The pictures for the slides by their numbers, for the user's request.
    /// </summary>
    /// <remarks>
    /// The names are those of the user's files, so they pass the prompt injection filter and go with the
    /// request, like the paths of the attached documents, rather than into the system prompt. By default,
    /// the texts which describe the attached images follow the request, numbered on their own, see
    /// AttachedImageBlocks: the pictures for the slides come first there, so both numbers match for them.
    /// The pictures of the library follow in the numbering of PICTURES, but not among the images. A model
    /// which gets neither the pictures nor their descriptions has only their names to go by.<br/><br/>
    ///
    /// Unless the images themselves go along, the request names each picture once more and reports what the
    /// filter removed from its name, see AttachedImageBlocks.NamesForAI. The user hears about it only there.
    /// </remarks>
    /// <param name="guardService">The prompt injection filter.</param>
    /// <param name="promptInjectionScope">The request, which reports once what the filter removed.</param>
    /// <param name="pictures">The pictures taken at the start of the request, in the order the model numbers them.</param>
    /// <param name="delivery">What the model gets of the attached images.</param>
    /// <returns>The section of the request; empty without pictures.</returns>
    internal static async Task<string> PromptPictureListAsync(PromptInjectionGuardService guardService, PromptInjectionReportingScope promptInjectionScope, IReadOnlyList<FileAttachment> pictures, ImageDelivery delivery)
    {
        if (pictures.Count == 0)
            return string.Empty;

        var names = await guardService.SanitizeNamesAsync([..pictures.Select(picture => picture.NameForAI())], promptInjectionScope, wasReported: delivery is not ImageDelivery.NATIVE);
        var list = string.Join('\n',names.Select((name, index) => $"- Picture {index + 1}: {name}"));
        var seeing = delivery switch
        {
            ImageDelivery.NATIVE => "The images attached to this request start with these pictures, in this order.",
            ImageDelivery.DESCRIBED => pictures.Count == 1
                ? "You get this picture as a text at the end of this request, as Image 1. Place it by what that text says it shows. Any further image there is source material, not a picture for a slide."
                : $"You get these pictures as texts at the end of this request: Image 1 describes picture 1, and so on up to Image {pictures.Count}. Place them by what these texts say they show. Any further image there is source material, not a picture for a slide.",
            _ => "You cannot see these pictures. Place them by what their names say.",
        };

        return $"""

                # PICTURES
                {seeing}
                {list}
                """;
    }

    private string PromptSlideCount()
    {
        var expectedSlideCount = this.ExpectedSlideCount;
        if (expectedSlideCount <= 0)
            return "    - Choose as many slides as the content needs.";

        return this.HasChosenTemplateSlides
            ? $"    - The presentation has exactly {expectedSlideCount} slides, the title slide and the template slides included."
            : $"    - The presentation has exactly {expectedSlideCount} slides, the title slide included.";
    }

    /// <summary>
    /// The rules for the slides of the template the user chose; empty when the user chose none.
    /// </summary>
    /// <remarks>
    /// The slides themselves come with the user's request, as TEMPLATE_SLIDES, since their texts are
    /// content of a file rather than instructions.
    /// </remarks>
    private string PromptTemplateSlides()
    {
        if (!this.HasChosenTemplateSlides)
            return string.Empty;

        return """

                 # Template slides
                 The user chose slides of the template to use in the presentation. TEMPLATE_SLIDES lists them in their order, each one either to keep unchanged or to edit.
                     - Write a slide to keep as { "template_slide": <its number> } and nothing else. Add "starts_chapter": true where it opens a chapter.
                     - Write a slide to edit with "template_slide": <its number> and its new content in the usual fields, which fill the slots its entry names. Leave out "layout": the slide keeps its own. A slot you neither fill nor remove keeps the content of the template slide, and so does every element you do not remove.
                     - Where an entry gives a slot its place and size "on this slide", the slide moved or resized it, e.g., to make room for a picture of its own, or carries it as a copy of another slot, e.g., a further heading with its text. Fill such a slot like any other, and stay within the lines and characters stated there rather than those of the layout.
                     - An entry to edit also lists the elements the slide carries besides its slots, e.g., pictures, text boxes, charts, or tables of its own, with their place and the slots they overlap. List what the slide no longer shows in "remove", by the names the entry uses, e.g., "remove": ["element 2", "label 1"].
                     - Remove what does not fit the new content: samples and hints of the template, e.g., placeholder pictures, sample texts such as "Lorem ipsum", or a request to name the source of a picture; old content of a slot which no longer fits; and every element which overlaps a slot you fill, unless it covers most of the slide as a background. Keep what still belongs to the slide, e.g., a logo or a decoration. Never fill and remove the same slot, and never remove the title.
                     - Use every listed slide exactly once, in the listed order. Add new slides before, between, and after them, wherever the content calls for it.
                     - Do not repeat on a new slide what a kept slide says already.
                     - Example: "slides": [{ "template_slide": 1 }, { "layout": "L3", "title": "..." }, { "template_slide": 3, "title": "...", "texts": [["..."]], "remove": ["element 1"] }]
                 """;
    }

    /// <summary>
    /// The rules for the placeholders of AI Studio which the presentation shows; empty when it shows none.
    /// </summary>
    /// <remarks>
    /// The placeholders themselves come with the user's request, as PLACEHOLDERS, next to the template slides which may
    /// show them.
    /// </remarks>
    private string PromptPlaceholderRules() => this.planningPlaceholders.Count == 0
        ? string.Empty
        : """

             # Placeholders
             The template shows placeholders, which PLACEHOLDERS lists by their names, each with its kind and what it stands for, e.g., the name of the project in a corner of every slide. AI Studio writes their values into the slides.
                 - Give every placeholder of PLACEHOLDERS its value in "placeholders", by its name, e.g., "placeholders": { "project.name": "...", "date": "2026-03-14", "meeting.participants": ["...", "..."] }.
                 - Take the values from the source material and from these instructions, e.g., today's date for the date of the presentation. Write "" when neither gives a value, and never make one up.
                 - Write a date as YYYY-MM-DD and a time as HH:mm, since AI Studio writes them in the language of the presentation. Write a list as an array of strings, and every other value as one string, in one line unless its kind is lines or content.
                 - A value appears on the slides exactly as written, without Markdown.
             """;

    /// <summary>
    /// The placeholders of AI Studio which the presentation shows, for the user's request; empty when it shows none.
    /// </summary>
    /// <remarks>
    /// The list holds only the names and descriptions of the catalog of AI Studio, never a text of the template, so it
    /// needs no prompt injection filter.
    /// </remarks>
    private static string PromptPlaceholderList(IReadOnlyList<TemplatePlaceholder> placeholders) => placeholders.Count == 0
        ? string.Empty
        : $"""

           # PLACEHOLDERS
           {string.Join('\n', placeholders.Select(placeholder => $"- {placeholder.Name} ({placeholder.Kind.ToString().ToLowerInvariant()}): {placeholder.Description}"))}
           """;

    /// <summary>
    /// The rule for the field listing what an edited template slide removes; empty when the user
    /// edits no template slide, so that the model does not hear of the field at all.
    /// </summary>
    private string PromptRemoveRule() => this.template is not null && this.templateSlideUses.Any(use => use is TemplateSlideUse.EDIT)
        ? """
               - "remove" lists the slots and elements a template slide to edit no longer shows, by the names TEMPLATE_SLIDES uses. Leave it out on every other slide.
           """
        : string.Empty;

    /// <summary>
    /// The layouts the model plans with, for the user's request.
    /// </summary>
    /// <remarks>
    /// The catalog names the layouts as the author of the template named them. These names come from
    /// a file, which may carry instructions of somebody else, so the catalog goes with the request
    /// rather than into the system prompt, and the layouts of a template pass the prompt injection
    /// filter like its slides. The layouts of a plain presentation come from the code.
    /// </remarks>
    /// <param name="guardService">The prompt injection filter.</param>
    /// <param name="promptInjectionScope">The action of the request, which reports what the filter removed.</param>
    /// <param name="catalog">The layouts taken at the start of the request.</param>
    /// <param name="templatePath">The template the layouts were read from; empty for the layouts of a plain presentation.</param>
    /// <returns>The section of the request.</returns>
    private static async Task<string> PromptLayoutsAsync(PromptInjectionGuardService guardService, PromptInjectionReportingScope promptInjectionScope, PresentationTemplate catalog, string templatePath)
    {
        var layouts = catalog.ToCatalogPrompt();
        if (templatePath.Length > 0)
            layouts = await guardService.SanitizeAsync(layouts, PromptInjectionSource.FileContent(templatePath), promptInjectionScope);

        return $"""

                # LAYOUTS
                {layouts}
                """;
    }

    /// <summary>
    /// The slides of the template the user chose, with what they hold, for the user's request.
    /// </summary>
    /// <remarks>
    /// Their texts come from a file, which may carry instructions of somebody else, so they pass the
    /// prompt injection filter like every attached document.
    /// </remarks>
    /// <param name="guardService">The prompt injection filter.</param>
    /// <param name="promptInjectionScope">The action of the request, which reports what the filter removed.</param>
    /// <param name="catalog">The layouts and slides taken at the start of the request.</param>
    /// <param name="templatePath">The template they were read from; empty without a template.</param>
    /// <param name="templateSlideUses">What the user chose for each slide of the template.</param>
    /// <returns>The section of the request; empty when the user chose no slide.</returns>
    private static async Task<string> PromptTemplateSlidesAsync(PromptInjectionGuardService guardService, PromptInjectionReportingScope promptInjectionScope, PresentationTemplate catalog, string templatePath, IReadOnlyList<TemplateSlideUse> templateSlideUses)
    {
        if (templatePath.Length == 0 || catalog.ToTemplateSlidesPrompt(templateSlideUses) is not { Length: > 0 } templateSlides)
            return string.Empty;

        var sanitizedTemplateSlides = await guardService.SanitizeAsync(templateSlides, PromptInjectionSource.FileContent(templatePath), promptInjectionScope);
        return $"""

                # TEMPLATE_SLIDES
                {sanitizedTemplateSlides}
                """;
    }

    private string PromptBulletPoints()
    {
        var count = this.numberOfBulletPoints > 0
            ? $"    - A slide has at most {this.numberOfBulletPoints} main points, all its text slots together. Fewer are fine where the content needs fewer."
            : "    - Choose between 1 and 7 main points per text slot, as its space allows.";

        return $"""
                {count}
                    - Every point is short: at most 12 words, clear, and directly related to the slide title.
                """;
    }

    /// <summary>
    /// Reads the slide deck out of an answer and checks it against the layouts it was planned for.
    /// </summary>
    /// <returns>The deck, or none when the answer cannot be read, with the issues, written for the model.</returns>
    private CheckedAnswer CheckAnswer(string answer, PresentationTemplate catalog, int pictureCount, LibraryPictures libraryPictures, IReadOnlyList<TemplateSlideUse> chosenTemplateSlideUses, ChosenLayouts chosenLayouts, IReadOnlyList<TemplatePlaceholder> placeholders)
    {
        if (!SlideDeckSpec.TryParse(answer, out var deck, out var issue))
            return new CheckedAnswer(null, [issue]);

        return new CheckedAnswer(deck, SlideDeckSpecValidator.Validate(deck, catalog, pictureCount, this.ExpectedSlideCount, chosenTemplateSlideUses, chosenLayouts, this.numberOfBulletPoints, libraryPictures, placeholders));
    }

    private static string RepairPromptOf(IReadOnlyList<string> issues)
    {
        var listedIssues = string.Join('\n',issues.Take(MAX_REPORTED_ISSUES).Select(issue => $"- {issue}"));
        return $"""
                Your JSON does not fit the layouts yet:
                {listedIssues}

                Answer with the complete corrected JSON object and nothing else.
                """;
    }

    /// <summary>
    /// Shows the slide deck as an outline, which is the visible result of the assistant.
    /// </summary>
    /// <remarks>
    /// The outline becomes the last block of the chat, so copying the result, exporting it, and
    /// sending it to a chat all work with the outline rather than with the JSON behind it.
    /// </remarks>
    private void ShowOutline(SlideDeckSpec deck, PresentationTemplate catalog, IReadOnlyDictionary<int, string> pictureNames)
    {
        var outline = new ContentBlock
        {
            Time = DateTimeOffset.Now,
            ContentType = ContentType.TEXT,
            Role = ChatRole.AI,
            HideFromUser = false,
            Content = new ContentText { Text = deck.ToMarkdownOutline(catalog, pictureNames) },
        };

        this.ChatThread?.Blocks.Add(outline);
        this.ResultingContentBlock = outline;
    }

    private void RestoreSlideDeck() => this.slideDeck = this.slideDeckAnswer.Length > 0 && SlideDeckSpec.TryParse(this.slideDeckAnswer, out var deck, out _) ? deck : null;

    private async Task CreatePresentationFileAsync()
    {
        if (!this.CanCreatePresentation || this.slideDeck is not { } deck)
            return;

        var fileName = FileExportFormatExtensions.ToFileNameFragment(deck.Title);
        var response = await this.RustService.SaveFile(T("Save the presentation"), [FileTypes.POWER_POINT_PRESENTATION], $"{(fileName.Length == 0 ? "presentation" : fileName)}.pptx");
        if (response.UserCancelled)
            return;

        var targetPath = response.SaveFilePath;
        this.isWritingPresentation = true;
        this.StateHasChanged();

        // Pictures make this take seconds, since each of them is prepared anew:
        await using var feedback = new FileExportFeedback();
        feedback.ShowRunning(targetPath);
        try
        {
            // The slides speak the language the user chose for them, and so do their dates; a language of their own falls back to that of the app:
            var culture = this.selectedTargetLanguage.IETFTag is { Length: > 0 } languageTag ? CommonTools.DeriveActiveCultureOrInvariant(languageTag) : Tools.PluginSystem.I18N.I.Culture;
            var options = new PresentationWriteOptions(this.variantLabel, this.footerText.Trim(), this.keepEmptyPicturePlaceholders)
            {
                PlaceholderValues = PresentationPlaceholderValues.Of(deck.Placeholders, culture),
            };

            var pictures = new RustPictureSource(this.RustService, this.slideDeckPicturePaths, this.slideDeckIconNumbers);
            var result = await PresentationFile.CreateAsync(this.slideDeckTemplatePath, targetPath, deck, this.slideDeckBasis, options, pictures, this.Logger, CancellationToken.None);
            if (!result.IsWritten)
            {
                this.Logger.LogWarning("The PowerPoint template '{TemplatePath}' changed since the slides were planned.", this.slideDeckTemplatePath);
                await this.MessageBus.SendError(new(AppIcons.SLIDES, TA("The template has changed since the slides were planned. Please create the slides again.")));
                return;
            }

            var placements = deck.Slides.SelectMany(slide => slide.Pictures).ToList();
            this.Logger.LogInformation("The slide assistant saved {SlideCount} slides to '{FilePath}', with {PlacedPictureCount} of {PictureCount} pictures placed and empty picture placeholders {EmptyPicturePlaceholders}.", deck.Slides.Count, targetPath, placements.Count(number => !result.SkippedPictures.Contains(number)), placements.Count, this.keepEmptyPicturePlaceholders ? "kept" : "left out");
            if (result.SkippedPictures.Count > 0)
            {
                var names = result.SkippedPictures.Select(number => this.slideDeckPicturePaths.TryGetValue(number, out var picturePath) ? Path.GetFileName(picturePath) : number.ToString(CultureInfo.InvariantCulture));
                await this.MessageBus.SendWarning(new(AppIcons.IMAGE_NOT_SUPPORTED, string.Format(T("These pictures could not be placed, because PowerPoint cannot show their format or they cannot be read: {0}"), string.Join(", ", names))));
            }

            if (result.UnfilledPlaceholders.Count > 0)
            {
                this.Logger.LogInformation("The slide assistant removed {UnfilledCount} placeholders of the template which got no value.", result.UnfilledPlaceholders.Count);
                await this.MessageBus.SendWarning(new(AppIcons.SLIDES, string.Format(T("These placeholders of the template got no value, so AI Studio removed them from the slides: {0}"), string.Join(", ", result.UnfilledPlaceholders.Select(name => $"{{{{{name}}}}}")))));
            }

            await feedback.SucceededAsync(AppIcons.SLIDES, T("The PowerPoint file was created."), targetPath, true);
        }
        catch (Exception e)
        {
            this.Logger.LogError(e, "Creating the PowerPoint file '{FilePath}' failed.", targetPath);
            await this.MessageBus.SendError(new(AppIcons.SLIDES, TA("The PowerPoint file could not be created. Please check that the template can be read and that the target file is not open in another program.")));
        }
        finally
        {
            this.isWritingPresentation = false;
            this.StateHasChanged();
        }
    }

    /// <summary>
    /// A slide deck read out of an answer of the model, with what is wrong with it.
    /// </summary>
    /// <param name="Deck">The deck; null when the answer cannot be read.</param>
    /// <param name="Issues">The issues, written for the model; empty when the deck fits.</param>
    private sealed record CheckedAnswer(SlideDeckSpec? Deck, IReadOnlyList<string> Issues);
}