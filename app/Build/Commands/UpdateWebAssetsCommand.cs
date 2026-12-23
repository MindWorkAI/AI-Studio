using SharedTools;

namespace Build.Commands;

public sealed class UpdateWebAssetsCommand
{
    /// <summary>
    /// The pre-compressed copies and the source maps of the web assets. The app serves its web assets
    /// from the files embedded into it and uses neither, so they would only enlarge it.
    /// </summary>
    private static readonly HashSet<string> SKIPPED_EXTENSIONS = new(StringComparer.OrdinalIgnoreCase) { ".br", ".gz", ".map" };

    /// <summary>
    /// The files and folders of the packages which the app does not use, relative to the folder with
    /// the assets of all packages.
    /// </summary>
    /// <remarks>
    /// MudBlazor.Markdown still ships MathJax and its fonts, although nothing in the package loads
    /// them anymore. The app has a copy of its own in wwwroot/mathjax.
    /// </remarks>
    private static readonly string[] SKIPPED_PATHS =
    [
        Path.Join("MudBlazor.Markdown", "MudBlazor.Markdown.MathJax.min.js"),
        Path.Join("MudBlazor.Markdown", "output") + Path.DirectorySeparatorChar
    ];

    /// <summary>
    /// Defines the command "update-web".
    /// </summary>
    public static Command CreateCommand()
    {
        var command = new Command("update-web", "Update web assets");
        command.SetAction(_ => new UpdateWebAssetsCommand().UpdateWebAssets());
        return command;
    }

    public void UpdateWebAssets()
    {
        if(!Environment.IsWorkingDirectoryValid())
            return;

        Console.WriteLine("=========================");
        Console.Write("- Updating web assets ...");
        
        var rid = Environment.GetCurrentRid();
        var cwd = Environment.GetAIStudioDirectory();
        var contentPath = Path.Join(cwd, "bin", "release", Environment.DOTNET_VERSION, rid.MicrosoftRid, "publish", "wwwroot", "_content");
        
        var isMudBlazorDirectoryPresent = Directory.Exists(Path.Join(contentPath, "MudBlazor"));
        if (!isMudBlazorDirectoryPresent)
        {
            Console.WriteLine();
            Console.WriteLine($"- Error: No web assets found for RID '{rid}'. Please publish the project first.");
            return;
        }
        
        //
        // The destination also holds files of our own, such as the code editor. Hence, we replace
        // only the folder of each package, so that files a package no longer ships disappear:
        //
        var destinationPath = Path.Join(cwd, "wwwroot", "system");
        var counter = 0;
        foreach (var packagePath in Directory.EnumerateDirectories(contentPath))
        {
            var packageDestinationPath = Path.Join(destinationPath, Path.GetFileName(packagePath));
            if (Directory.Exists(packageDestinationPath))
                Directory.Delete(packageDestinationPath, true);

            foreach (var sourcePath in Directory.EnumerateFiles(packagePath, "*", SearchOption.AllDirectories))
            {
                if (SKIPPED_EXTENSIONS.Contains(Path.GetExtension(sourcePath)))
                    continue;

                var assetPath = Path.GetRelativePath(contentPath, sourcePath);
                if (SKIPPED_PATHS.Any(path => assetPath.StartsWith(path, StringComparison.Ordinal)))
                    continue;

                counter++;
                var targetPath = Path.Join(packageDestinationPath, Path.GetRelativePath(packagePath, sourcePath));
                var targetDirectory = Path.GetDirectoryName(targetPath);
                if (targetDirectory != null)
                    Directory.CreateDirectory(targetDirectory);

                File.Copy(sourcePath, targetPath, true);
            }
        }

        Console.WriteLine($" {counter:###,###} web assets updated successfully.");
        Console.WriteLine();
    }
}