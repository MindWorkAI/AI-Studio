using System.Text.RegularExpressions;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Finds out whether a file which AI Studio writes as a Flatpak would reach the computer of the user.
/// </summary>
/// <remarks>
/// Where a Flatpak may not reach a folder, its sandbox may show an empty one in its place, e.g., for a folder which the
/// user or an organization took the right away from, or around a folder which the sandbox does show. Such a stand-in lives
/// in memory: AI Studio may write into it, and even reads its files back, but they are gone once it stops.
/// </remarks>
internal static partial class FlatpakSandbox
{
    /// <summary>
    /// Where Linux lists what the sandbox shows, one line for each place.
    /// </summary>
    private const string MOUNTS_FILE = "/proc/self/mountinfo";

    /// <summary>
    /// Whether the files of a folder live in memory, and so only as long as the sandbox does.
    /// </summary>
    /// <param name="folderPath">The full path of the folder, which need not exist yet.</param>
    public static bool IsStandIn(string folderPath)
    {
        // Elsewhere, there is neither a sandbox nor this list:
        if (!OperatingSystem.IsLinux())
            return false;

        try
        {
            return FindFileSystem(File.ReadLines(MOUNTS_FILE), PathTools.ResolveLinks(folderPath)) is "tmpfs" or "ramfs";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Finds the kind of file system on which a path lies.
    /// </summary>
    /// <remarks>
    /// DriveInfo.DriveFormat reads the same list, but takes the places as they are written there. In them, a space is
    /// \040, so it never finds the folder "AI Studio" and names the file system of the folder around it instead. A line
    /// looks like this:<br/><br/>
    /// 36 35 98:0 /root/of/the/mount /home/user/AI\040Studio rw,noatime master:1 - ext4 /dev/sda1 rw
    /// </remarks>
    /// <param name="mounts">The lines of the list.</param>
    /// <param name="path">The full path, with its links resolved. It need not exist.</param>
    /// <returns>The kind, e.g., ext4 or tmpfs; null when the list does not name it.</returns>
    internal static string? FindFileSystem(IEnumerable<string> mounts, string path)
    {
        string? fileSystem = null;
        var longestPlace = 0;
        foreach (var mount in mounts)
        {
            // The number of fields before the dash varies, but the place is always the fifth:
            var fields = mount.Split(' ');
            var dashIndex = Array.IndexOf(fields, "-", Math.Min(5, fields.Length));
            if (dashIndex < 0 || dashIndex + 1 >= fields.Length)
                continue;

            // The innermost place counts and, for the same place, the last line, which hides the ones before it:
            var place = EscapedCharacter().Replace(fields[4], match => $"{(char)Convert.ToInt32(match.Groups[1].Value, 8)}");
            if (place.Length < longestPlace || !Holds(place, path))
                continue;

            longestPlace = place.Length;
            fileSystem = fields[dashIndex + 1];
        }

        return fileSystem;
    }

    private static bool Holds(string place, string path) => place is "/" || string.Equals(path, place, StringComparison.Ordinal) || path.StartsWith($"{place}/", StringComparison.Ordinal);

    /// <summary>
    /// A character which the list writes as its number in the octal system: a space, a tab, a line break, a backslash, or a hash.
    /// </summary>
    [GeneratedRegex(@"\\([0-7]{3})")]
    private static partial Regex EscapedCharacter();
}