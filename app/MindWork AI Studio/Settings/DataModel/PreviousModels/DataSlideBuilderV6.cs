using System.Text.Json.Serialization;

using AIStudio.Assistants.SlideBuilder;
using AIStudio.Provider;
using AIStudio.Tools.PowerPoint;

namespace AIStudio.Settings.DataModel.PreviousModels;

/// <summary>
/// The settings of the Slide Assistant, as settings files up to version V6 store them.
/// </summary>
/// <remarks>
/// They name the template by the path of its file, which version V7 replaced by the ID of a format template.
/// </remarks>
public sealed class DataSlideBuilderV6
{
    /// <summary>
    /// The PowerPoint presentation or template (.pptx, .potx) whose layouts the slides use; empty for none.
    /// </summary>
    /// <remarks>
    /// A template which a configuration plugin ships lies below the data directory and is stored relative to it.
    /// </remarks>
    [JsonConverter(typeof(DataDirectoryRelativePathConverter))]
    public string TemplatePath { get; set; } = string.Empty;

    public string PreselectedFooterText { get; set; } = string.Empty;

    public int PreselectedMaxBulletPointsPerSlide { get; set; }

    public bool PreselectedKeepEmptyPicturePlaceholders { get; set; }

    public string PreselectedPictureLibraryPath { get; set; } = string.Empty;

    public Dictionary<LayoutPurpose, string> PreselectedLayouts { get; set; } = [];

    public Dictionary<int, TemplateSlideUse> PreselectedTemplateSlideUses { get; set; } = [];

    public bool PreselectOptions { get; set; } = true;

    public string PreselectedProfile { get; set; } = string.Empty;

    public string PreselectedProvider { get; set; } = string.Empty;

    public CommonLanguages PreselectedTargetLanguage { get; set; }

    public string PreselectedOtherLanguage { get; set; } = string.Empty;

    public AudienceProfile PreselectedAudienceProfile { get; set; }

    public AudienceAgeGroup PreselectedAudienceAgeGroup { get; set; }

    public AudienceOrganizationalLevel PreselectedAudienceOrganizationalLevel { get; set; }

    public AudienceExpertise PreselectedAudienceExpertise { get; set; }

    public PresentationOccasion PreselectedOccasion { get; set; }

    public string PreselectedOtherOccasion { get; set; } = string.Empty;

    public string PreselectedImportantAspects { get; set; } = string.Empty;

    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ConfidenceLevel.NONE;
}