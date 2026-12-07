using System.Globalization;

namespace Build.Commands;

/// <summary>
/// A version of AI Studio, e.g., 26.11.1, which stands for the first release of November 2026.
/// </summary>
/// <param name="VersionText">The version as text, without the leading v of a tag, e.g., 26.11.1.</param>
/// <param name="Major">The year of the version, e.g., 26.</param>
/// <param name="Minor">The month of the version, e.g., 11.</param>
/// <param name="Patch">The number of the release within its month, starting at 1.</param>
public record AppVersion(string VersionText, int Major, int Minor, int Patch) : IComparable<AppVersion>
{
    /// <summary>
    /// The name of the git tag and of the release of this version, e.g., v26.11.1.
    /// </summary>
    public string Tag => $"v{this.VersionText}";

    /// <summary>
    /// Reads a version from the name of its tag, e.g., v26.11.1.
    /// </summary>
    /// <param name="tag">The name of the tag, with its leading v.</param>
    /// <returns>The version, or null when the name is not the tag of a version.</returns>
    public static AppVersion? FromTag(string tag)
    {
        if (!tag.StartsWith('v'))
            return null;

        var parts = tag[1..].Split('.');
        if (parts.Length is not 3)
            return null;

        var numbers = new int[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            //
            // Only plain digits count. int.TryParse alone would also take a sign or spaces, which
            // no tag of a release has:
            //
            if (parts[index].Length is 0 || !parts[index].All(char.IsAsciiDigit) || !int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
                return null;
        }

        return new($"{numbers[0]}.{numbers[1]}.{numbers[2]}", numbers[0], numbers[1], numbers[2]);
    }

    /// <inheritdoc />
    public int CompareTo(AppVersion? other)
    {
        if (other is null)
            return 1;

        var major = this.Major.CompareTo(other.Major);
        if (major is not 0)
            return major;

        var minor = this.Minor.CompareTo(other.Minor);
        return minor is not 0 ? minor : this.Patch.CompareTo(other.Patch);
    }
}