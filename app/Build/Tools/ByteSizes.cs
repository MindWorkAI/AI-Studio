using System.Globalization;

namespace Build.Tools;

/// <summary>
/// Describes sizes of files for the output of the build script.
/// </summary>
public static class ByteSizes
{
    private const long KILOBYTE = 1024;
    private const long MEGABYTE = 1024 * KILOBYTE;
    private const long GIGABYTE = 1024 * MEGABYTE;

    /// <summary>
    /// Describes a size with the largest unit which fits, e.g., 145.6 MB.
    /// </summary>
    /// <remarks>
    /// The output of the build script is English, so the numbers use the invariant culture, whatever the system uses.
    /// </remarks>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The size with its unit.</returns>
    public static string Describe(long bytes) => bytes switch
    {
        >= GIGABYTE => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)GIGABYTE:0.00} GB"),
        >= MEGABYTE => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)MEGABYTE:0.0} MB"),
        >= KILOBYTE => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)KILOBYTE:0.0} KB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{bytes} bytes"),
    };
}