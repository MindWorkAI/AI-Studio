using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

public sealed class DirectoryFileTraversalTests
{
    [Test]
    public async Task HiddenFilesAndFoldersAreLeftOutByDefaultAndCanBeIncluded()
    {
        var directoryPath = Path.Combine(Path.GetTempPath(), $"ai-studio-hidden-folders-{Guid.NewGuid():N}");
        var hiddenDirectoryPath = Path.Combine(directoryPath, ".hidden");
        var visibleFilePath = Path.Combine(directoryPath, "notes.md");
        var hiddenFilePath = Path.Combine(directoryPath, ".env");
        var fileInHiddenDirectoryPath = Path.Combine(hiddenDirectoryPath, "notes.txt");
        Directory.CreateDirectory(hiddenDirectoryPath);

        try
        {
            await File.WriteAllTextAsync(visibleFilePath, "Visible notes");
            await File.WriteAllTextAsync(hiddenFilePath, "API_KEY=secret");
            await File.WriteAllTextAsync(fileInHiddenDirectoryPath, "Hidden notes");

            var visibleOnly = DirectoryFileTraversal.EnumerateFiles(directoryPath, true, false).ToList();
            var includingHidden = DirectoryFileTraversal.EnumerateFiles(directoryPath, true, true).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(visibleOnly, Is.EqualTo(new[] { visibleFilePath }), "Like * in a shell, nothing hidden is found unless asked for.");
                Assert.That(includingHidden, Is.EquivalentTo(new[] { visibleFilePath, hiddenFilePath, fileInHiddenDirectoryPath }));
            }
        }
        finally
        {
            Directory.Delete(directoryPath, true);
        }
    }

    [Test]
    public async Task APatternWhichBeginsWithADotSelectsHiddenFilesButEntersNoHiddenFolder()
    {
        var directoryPath = Path.Combine(Path.GetTempPath(), $"ai-studio-hidden-pattern-{Guid.NewGuid():N}");
        var hiddenDirectoryPath = Path.Combine(directoryPath, ".github");
        var gitignorePath = Path.Combine(directoryPath, ".gitignore");
        var environmentPath = Path.Combine(directoryPath, ".env");
        var fileInHiddenDirectoryPath = Path.Combine(hiddenDirectoryPath, ".gitignore");
        Directory.CreateDirectory(hiddenDirectoryPath);

        try
        {
            await File.WriteAllTextAsync(gitignorePath, "bin/");
            await File.WriteAllTextAsync(environmentPath, "API_KEY=secret");
            await File.WriteAllTextAsync(fileInHiddenDirectoryPath, "obj/");
            var patterns = FileNamePatterns.Parse("*;.gitignore");

            var files = DirectoryFileTraversal.EnumerateFiles(
                directoryPath,
                true,
                false,
                includeHiddenFile: filePath => FileNamePatterns.NamesHiddenFile(filePath, patterns)).ToList();

            Assert.That(files, Is.EqualTo(new[] { gitignorePath }), "The pattern .gitignore names that file; * names no hidden file, and no pattern opens a hidden folder.");
        }
        finally
        {
            Directory.Delete(directoryPath, true);
        }
    }

    [Test]
    public async Task AFileHiddenByTheOperatingSystemIsLeftOutAsWell()
    {
        if (OperatingSystem.IsLinux())
            Assert.Ignore("Linux hides files by their names only.");

        var directoryPath = Path.Combine(Path.GetTempPath(), $"ai-studio-hidden-attribute-{Guid.NewGuid():N}");
        var hiddenFilePath = Path.Combine(directoryPath, "notes.txt");
        Directory.CreateDirectory(directoryPath);

        try
        {
            await File.WriteAllTextAsync(hiddenFilePath, "Hidden notes");
            File.SetAttributes(hiddenFilePath, File.GetAttributes(hiddenFilePath) | FileAttributes.Hidden);
            if (!File.GetAttributes(hiddenFilePath).HasFlag(FileAttributes.Hidden))
                Assert.Ignore("The file system of the temporary folder cannot hide files.");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(DirectoryFileTraversal.EnumerateFiles(directoryPath, false, false), Is.Empty);
                Assert.That(DirectoryFileTraversal.EnumerateFiles(directoryPath, false, true), Is.EqualTo(new[] { hiddenFilePath }));
                Assert.That(DirectoryFileTraversal.IsHiddenPath(hiddenFilePath), Is.True);
            }
        }
        finally
        {
            File.SetAttributes(hiddenFilePath, FileAttributes.Normal);
            Directory.Delete(directoryPath, true);
        }
    }

    [Test]
    public async Task AnExplicitlySelectedHiddenRootIsStillRead()
    {
        var parentPath = Path.Combine(Path.GetTempPath(), $"ai-studio-hidden-root-{Guid.NewGuid():N}");
        var hiddenRootPath = Path.Combine(parentPath, ".selected");
        var filePath = Path.Combine(hiddenRootPath, "notes.txt");
        Directory.CreateDirectory(hiddenRootPath);

        try
        {
            await File.WriteAllTextAsync(filePath, "Selected hidden root");

            Assert.That(DirectoryFileTraversal.EnumerateFiles(hiddenRootPath, true, false), Does.Contain(filePath));
        }
        finally
        {
            Directory.Delete(parentPath, true);
        }
    }

    [Test]
    public async Task FilesComeInAFixedOrdinalOrderWithTheFilesOfAFolderBeforeItsSubfolders()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-traversal-order-{Guid.NewGuid():N}");

        //
        // Names of several scripts, and a decomposed ä as macOS writes it. The traversal sorts the
        // names as the file system returns them, so the decomposed one keeps its two code points:
        //
        string[] rootFileNames = ["b.txt", "a.txt", "Z.txt", "Ärger.txt", "Ma\u0308rz.txt", "ß€.txt", "été.txt", "øşł.txt", "жук.txt", "日本.txt", "한.txt"];
        string[] expectedRelativePaths =
        [
            ..rootFileNames.Order(StringComparer.Ordinal),
            Path.Combine("Sub0", "w.txt"),
            Path.Combine("sub1", "x.txt"),
            Path.Combine("sub1", "inner", "z.txt"),
            Path.Combine("sub2", "y.txt")
        ];

        try
        {
            Directory.CreateDirectory(Path.Combine(rootPath, "sub2"));
            Directory.CreateDirectory(Path.Combine(rootPath, "sub1", "inner"));
            Directory.CreateDirectory(Path.Combine(rootPath, "Sub0"));
            foreach (var relativePath in expectedRelativePaths.Reverse())
                await File.WriteAllTextAsync(Path.Combine(rootPath, relativePath), "content");

            var askedFolders = new List<string>();
            var entries = DirectoryFileTraversal.EnumerateFileEntries(rootPath, true, false, includeDirectory: path =>
            {
                askedFolders.Add(Path.GetFileName(path));
                return true;
            }).ToList();

            var paths = DirectoryFileTraversal.EnumerateFiles(rootPath, true, false).ToList();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(entries.Select(entry => Path.GetRelativePath(rootPath, entry.FullName)), Is.EqualTo(expectedRelativePaths));
                Assert.That(askedFolders, Is.EqualTo(new[] { "Sub0", "sub1", "sub2", "inner" }), "The callback hears about the subfolders of a folder in their order.");
                Assert.That(paths, Is.EqualTo(entries.Select(entry => entry.FullName)), "A second enumeration returns the same paths in the same order.");
            }
        }
        finally
        {
            Directory.Delete(rootPath, true);
        }
    }

    [Test]
    public async Task EntriesCarryTheSizeAndTheTimeOfTheLastChange()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-traversal-entries-{Guid.NewGuid():N}");
        var filePath = Path.Combine(rootPath, "Rechnung März.pdf");
        var lastChange = new DateTime(2025, 3, 14, 9, 26, 53, DateTimeKind.Utc);
        Directory.CreateDirectory(rootPath);

        try
        {
            await File.WriteAllBytesAsync(filePath, new byte[1234]);
            File.SetLastWriteTimeUtc(filePath, lastChange);

            var entry = DirectoryFileTraversal.EnumerateFileEntries(rootPath, true, false).Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(entry.FullName, Is.EqualTo(filePath));
                Assert.That(entry.Length, Is.EqualTo(1234));
                Assert.That(entry.LastWriteTimeUtc, Is.EqualTo(lastChange));
            }
        }
        finally
        {
            Directory.Delete(rootPath, true);
        }
    }

    [Test]
    public async Task ACancelledTokenEndsTheEnumerationBeforeTheNextFolderIsRead()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-traversal-cancel-{Guid.NewGuid():N}");
        var firstFilePath = Path.Combine(rootPath, "a.txt");
        Directory.CreateDirectory(Path.Combine(rootPath, "sub"));

        try
        {
            await File.WriteAllTextAsync(firstFilePath, "first");
            await File.WriteAllTextAsync(Path.Combine(rootPath, "sub", "b.txt"), "second");

            using var cancellation = new CancellationTokenSource();
            var foundFiles = new List<string>();
            var wasCancelled = false;
            try
            {
                foreach (var entry in DirectoryFileTraversal.EnumerateFileEntries(rootPath, true, false, token: cancellation.Token))
                {
                    foundFiles.Add(entry.FullName);
                    cancellation.Cancel();
                }
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(wasCancelled, Is.True);
                Assert.That(foundFiles, Is.EqualTo(new[] { firstFilePath }), "The subfolder is not read once the token is cancelled.");
            }
        }
        finally
        {
            Directory.Delete(rootPath, true);
        }
    }

    [Test]
    public async Task TheSelectionEnumeratesTheSameFilesAsEntriesAndHonorsTheToken()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-selection-entries-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(rootPath, "Finanzen"));
        Directory.CreateDirectory(Path.Combine(rootPath, "Projekte"));

        try
        {
            await File.WriteAllTextAsync(Path.Combine(rootPath, "notes.md"), "notes");
            await File.WriteAllTextAsync(Path.Combine(rootPath, "Finanzen", "Steuer.pdf"), "tax");
            await File.WriteAllTextAsync(Path.Combine(rootPath, "Projekte", "Plan.pdf"), "plan");
            var selection = new FolderFileSelection(["*"], FileExclusions.Parse("*finanzen*/"), true, false, FolderFileSelection.DEFAULT_MAX_FILE_SIZE_MEGABYTES);

            var entries = selection.EnumerateCandidateEntries(rootPath).Select(entry => entry.FullName).ToList();
            var cancelledToken = new CancellationToken(canceled: true);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(entries, Is.EqualTo(selection.EnumerateCandidates(rootPath)));
                Assert.That(entries, Is.EqualTo(new[] { Path.Combine(rootPath, "notes.md"), Path.Combine(rootPath, "Projekte", "Plan.pdf") }));
                Assert.That(() => selection.EnumerateCandidateEntries(rootPath, token: cancelledToken).ToList(), Throws.TypeOf<OperationCanceledException>());
            }
        }
        finally
        {
            Directory.Delete(rootPath, true);
        }
    }

    [Test]
    public async Task DeepLongPathsAndUnusualFileNamesRemainDiscoverable()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-long-path-{Guid.NewGuid():N}");
        var directoryPath = rootPath;
        var depth = 0;
        while (directoryPath.Length < 320)
        {
            directoryPath = Path.Combine(directoryPath, $"nested-{depth++}-{new string('x', 32)}");
        }

        var filePath = Path.Combine(directoryPath, "Dockerfile.開発 (final) [β] #1");

        try
        {
            Directory.CreateDirectory(directoryPath);
            await File.WriteAllTextAsync(filePath, "FROM alpine:latest\nRUN echo 'Grüße'");

            var discoveredFiles = DirectoryFileTraversal.EnumerateFiles(rootPath, true, false).ToList();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(filePath.Length, Is.GreaterThan(300));
                Assert.That(discoveredFiles, Does.Contain(filePath));
                Assert.That(FileNamePatterns.Matches(filePath, FileNamePatterns.Parse("Dockerfile*")), Is.True);
                Assert.That(FileNamePatterns.Matches(filePath, FileNamePatterns.Parse(":text:")), Is.True);
            }
        }
        finally
        {
            if (Directory.Exists(rootPath))
                Directory.Delete(rootPath, true);
        }
    }

    [Test]
    public async Task AWorkTreeLeftOutGivesNoFilesAndIsNotEntered()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-traversal-work-trees-{Guid.NewGuid():N}");
        var rootFilePath = Path.Combine(rootPath, "a.txt");
        var linkedFilePath = Path.Combine(rootPath, "linked", "e.txt");
        var otherFilePath = Path.Combine(rootPath, "other", "d.txt");
        Directory.CreateDirectory(Path.Combine(rootPath, ".git"));
        Directory.CreateDirectory(Path.Combine(rootPath, "repo", ".git"));
        Directory.CreateDirectory(Path.Combine(rootPath, "repo", "sub"));
        Directory.CreateDirectory(Path.Combine(rootPath, "linked"));
        Directory.CreateDirectory(Path.Combine(rootPath, "other"));

        try
        {
            await File.WriteAllTextAsync(rootFilePath, "root");
            await File.WriteAllTextAsync(Path.Combine(rootPath, "repo", "b.txt"), "held");
            await File.WriteAllTextAsync(Path.Combine(rootPath, "repo", "sub", "c.txt"), "held below");
            await File.WriteAllTextAsync(Path.Combine(rootPath, "linked", ".git"), "gitdir: ../.git/worktrees/linked");
            await File.WriteAllTextAsync(linkedFilePath, "linked");
            await File.WriteAllTextAsync(otherFilePath, "other");

            var askedWorkTrees = new List<string>();
            var files = DirectoryFileTraversal.EnumerateFiles(rootPath, true, false).ToList();
            var filesLeavingOutRepo = DirectoryFileTraversal.EnumerateFileEntries(rootPath, true, false, includeWorkTree: workTreePath =>
            {
                askedWorkTrees.Add(Path.GetRelativePath(rootPath, workTreePath));
                return Path.GetFileName(workTreePath) is not "repo";
            }).Select(file => file.FullName).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(files, Has.Count.EqualTo(5), "Without the callback, nothing changes.");
                Assert.That(filesLeavingOutRepo, Is.EqualTo(new[] { rootFilePath, linkedFilePath, otherFilePath }));
                Assert.That(askedWorkTrees, Is.EqualTo(new[] { ".", "linked", "repo" }), "The root is asked as well; a .git file makes a work tree like a .git folder.");
            }
        }
        finally
        {
            Directory.Delete(rootPath, true);
        }
    }

    [Test]
    public async Task ARootWorkTreeIsFoundWithoutListingSubfolders()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-traversal-root-work-tree-{Guid.NewGuid():N}");
        var filePath = Path.Combine(rootPath, "a.txt");
        Directory.CreateDirectory(Path.Combine(rootPath, ".git"));

        try
        {
            await File.WriteAllTextAsync(filePath, "root");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(DirectoryFileTraversal.EnumerateFiles(rootPath, false, false), Is.EqualTo(new[] { filePath }));
                Assert.That(DirectoryFileTraversal.EnumerateFileEntries(rootPath, false, false, includeWorkTree: _ => false), Is.Empty);
            }
        }
        finally
        {
            Directory.Delete(rootPath, true);
        }
    }

    // No file system of a test computer holds such names; a SharePoint site opened through WebDAV hands them over.
    [TestCase("Term Sheet", "Term Sheet")]
    [TestCase("Term Sheet\0", "Term Sheet")]
    [TestCase("Verträge 開発\0\0", "Verträge 開発")]
    [TestCase("notes.md\0rest", "notes.md")]
    [TestCase("..data\0", "..data")]
    public void ANameEndsAtItsNullCharacter(string reportedName, string expectedName)
    {
        var folderPath = Path.GetTempPath();
        var path = DirectoryFileTraversal.CutAtNullCharacter(Path.Join(folderPath, reportedName));

        Assert.That(path, Is.EqualTo(Path.Join(folderPath, expectedName)));
        Assert.That(() => Path.GetFullPath(path!), Throws.Nothing);
    }

    [TestCase("\0")]
    [TestCase(".\0")]
    [TestCase("..\0")]
    public void ANameWhichLeadsBackToItsFolderIsLeftOut(string reportedName)
    {
        Assert.That(
            DirectoryFileTraversal.CutAtNullCharacter(Path.Join(Path.GetTempPath(), reportedName)),
            Is.Null,
            "Entering the folder itself or its parent again would never end.");
    }
}
