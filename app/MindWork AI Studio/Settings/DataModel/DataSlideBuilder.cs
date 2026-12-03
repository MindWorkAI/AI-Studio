using System.Linq.Expressions;

using AIStudio.Assistants.SlideBuilder;
using AIStudio.Provider;
using AIStudio.Tools.PowerPoint;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the settings of the Slide Assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public class DataSlideBuilder(Expression<Func<Data, DataSlideBuilder>>? configSelection = null) : IAssistantDataSourceSettings
{
    /// <summary>
    /// Initializes an unmanaged Slide Assistant settings instance.
    /// </summary>
    public DataSlideBuilder() : this(null)
    {
    }

    /// <summary>
    /// The PowerPoint presentation or template (.pptx, .potx) whose layouts the slides use.
    /// </summary>
    /// <remarks>
    /// Empty for no template, which makes the assistant plan an outline only. Like the other
    /// preselections, the template applies only while preselection is enabled: an organization
    /// which wants its corporate template used for sure locks PreselectOptions as well.
    /// </remarks>
    public string TemplatePath { get; set; } = ManagedConfiguration.Register(configSelection, value => value.TemplatePath, string.Empty);

    /// <summary>
    /// Preselect the footer text of the slides?
    /// </summary>
    public string PreselectedFooterText { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedFooterText, string.Empty);

    /// <summary>
    /// The most bullet points per slide the user can ask for.
    /// </summary>
    public const int MAX_BULLET_POINTS_PER_SLIDE = 7;

    /// <summary>
    /// Preselect the maximum number of bullet points per slide, all text slots of a slide together?
    /// </summary>
    /// <remarks>
    /// 0 sets no maximum, as in the assistant, where the LLM decides by the room of each layout. The
    /// number should fit the room for text in the layouts of the template, which is why organizations
    /// may dictate it.
    /// </remarks>
    public int PreselectedMaxBulletPointsPerSlide { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedMaxBulletPointsPerSlide, 0);

    /// <summary>
    /// Whether a number of bullet points per slide can be preselected: 0 for no maximum, or up to MAX_BULLET_POINTS_PER_SLIDE.
    /// </summary>
    public static bool IsValidMaxBulletPointsPerSlide(int value) => value is >= 0 and <= MAX_BULLET_POINTS_PER_SLIDE;

    /// <summary>
    /// Preselect keeping the picture placeholders which a new slide has no picture for?
    /// </summary>
    /// <remarks>
    /// Off by default: the slide leaves them out, as every other placeholder without content. When
    /// on, PowerPoint shows them while editing, for pictures of the user's own.
    /// </remarks>
    public bool PreselectedKeepEmptyPicturePlaceholders { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedKeepEmptyPicturePlaceholders, false);

    /// <summary>
    /// Preselect the folder of pictures and icons which the LLM may choose from by their names?
    /// </summary>
    /// <remarks>
    /// Empty for no picture library. Like the template, the folder applies only while preselection
    /// is enabled, and a configuration plugin may ship it and name it relative to its directory.
    /// </remarks>
    public string PreselectedPictureLibraryPath { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedPictureLibraryPath, string.Empty);

    /// <summary>
    /// Preselect the layouts for kinds of slides, i.e., the name of a layout of the template by kind of slide?
    /// </summary>
    /// <remarks>
    /// A kind of slide which is missing has no preference, and the LLM decides. Names instead of IDs
    /// keep the choices valid across sessions, computers, and versions of the template; a name which
    /// the current template lacks counts as no preference.
    /// </remarks>
    public Dictionary<LayoutPurpose, string> PreselectedLayouts { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedLayouts, new Dictionary<LayoutPurpose, string>());

    /// <summary>
    /// Preselect what the presentation does with the slides of the preselected template, by the number of each slide?
    /// </summary>
    /// <remarks>
    /// The slides count from 1, in the order of the file, hidden ones included. A slide which is
    /// missing is left out, as by default. The choices belong to the preselected template: for any
    /// other template, the assistant ignores them, since its slides are other ones.
    /// </remarks>
    public Dictionary<int, TemplateSlideUse> PreselectedTemplateSlideUses { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedTemplateSlideUses, new Dictionary<int, TemplateSlideUse>());

    /// <summary>
    /// Preselect any Slide Builder  options?
    /// </summary>
    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectOptions, true);
    
    /// <summary>
    /// Preselect a profile?
    /// </summary>
    public string PreselectedProfile { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProfile, string.Empty);
    
    /// <summary>
    /// Preselect a Slide Builder provider?
    /// </summary>
    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedProvider, string.Empty);
        
    /// <summary>
    /// Preselect the target language?
    /// </summary>
    public CommonLanguages PreselectedTargetLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedTargetLanguage, CommonLanguages.AS_IS);
    
    /// <summary>
    /// Preselect any other language?
    /// </summary>
    public string PreselectedOtherLanguage { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedOtherLanguage, string.Empty);
    
    /// <summary>
    /// Preselect the audience profile?
    /// </summary>
    public AudienceProfile PreselectedAudienceProfile { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedAudienceProfile, AudienceProfile.UNSPECIFIED);

    /// <summary>
    /// Preselect the audience age group?
    /// </summary>
    public AudienceAgeGroup PreselectedAudienceAgeGroup { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedAudienceAgeGroup, AudienceAgeGroup.UNSPECIFIED);

    /// <summary>
    /// Preselect the audience organizational level?
    /// </summary>
    public AudienceOrganizationalLevel PreselectedAudienceOrganizationalLevel { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedAudienceOrganizationalLevel, AudienceOrganizationalLevel.UNSPECIFIED);

    /// <summary>
    /// Preselect the audience expertise?
    /// </summary>
    public AudienceExpertise PreselectedAudienceExpertise { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedAudienceExpertise, AudienceExpertise.UNSPECIFIED);

    /// <summary>
    /// Preselect the occasion of the presentation?
    /// </summary>
    public PresentationOccasion PreselectedOccasion { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedOccasion, PresentationOccasion.UNSPECIFIED);

    /// <summary>
    /// Preselect any other occasion?
    /// </summary>
    public string PreselectedOtherOccasion { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedOtherOccasion, string.Empty);

    /// <summary>
    /// Preselect any important aspects that the Slide Builder should take into account?
    /// </summary>
    public string PreselectedImportantAspects { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedImportantAspects, string.Empty);
    
    /// <summary>
    /// The minimum confidence level required for a provider to be considered.
    /// </summary>
    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, x => x.MinimumProviderConfidence, ConfidenceLevel.NONE);

    /// <summary>
    /// The tools or tool collections to preselect in this assistant, as a configuration plugin presets them.
    /// </summary>
    /// <remarks>
    /// Only a configuration plugin sets this, locked or as an editable default. The user's own
    /// choice lives in DataTools.DefaultToolIdsByComponent, and AI Studio's own default in
    /// ToolSelectionFactoryDefaults; ToolRegistry.GetDefaultToolIds weighs all of them.
    /// </remarks>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);

    /// <inheritdoc />
    public bool ShowDataSourceSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowDataSourceSelection, true);

    /// <inheritdoc />
    public bool PreselectedDataSourcesDisabled { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesDisabled, true);

    /// <inheritdoc />
    public bool PreselectedDataSourcesAutomaticSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesAutomaticSelection, false);

    /// <inheritdoc />
    public bool PreselectedDataSourcesAutomaticValidation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesAutomaticValidation, false);

    /// <inheritdoc />
    public DataSourceRetrievalMode PreselectedDataSourcesRetrievalMode { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesRetrievalMode, DataSourceRetrievalMode.SEMANTIC_SEARCH);

    /// <inheritdoc />
    public List<string> PreselectedDataSourceIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourceIds, []);
}