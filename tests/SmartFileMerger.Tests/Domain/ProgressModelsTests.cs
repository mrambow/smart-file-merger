namespace SmartFileMerger.Tests.Domain;

using FluentAssertions;
using SmartFileMerger.Domain.Models;
using Xunit;

public sealed class ProgressModelsTests
{
    [Fact]
    public void RelativeFolderPath_WhenEmpty_NormalizesToRoot()
    {
        var folder = new RelativeFolderPath(string.Empty);

        folder.IsRoot.Should().BeTrue();
        folder.Value.Should().BeEmpty();
        folder.Should().Be(RelativeFolderPath.Root);
    }

    [Theory]
    [InlineData("Docs/2025/", @"Docs\2025")]
    [InlineData(@"sub\nested\", @"sub\nested")]
    [InlineData(@"a/b//c\", @"a\b\c")]
    [InlineData(@"docs\..'", @"docs\..'")]
    [InlineData("base'", "base'")]
    [InlineData("'base", "'base")]
    [InlineData(" base", " base")]
    [InlineData("'..", "'..")]
    [InlineData(" ..", " ..")]
    [InlineData("sub ", "sub ")]
    public void RelativeFolderPath_WhenNestedWithSlashes_NormalizesSeparatorsAndPreservesValidCharacters(string input, string expected)
    {
        var folder = new RelativeFolderPath(input);

        folder.IsRoot.Should().BeFalse();
        folder.Value.Should().Be(expected);
        folder.ToString().Should().Be(expected);
    }

    [Fact]
    public void RelativeFolderPath_WhenApostrophesOrEdgeSpacesDiffer_DoesNotMergeFolders()
    {
        var leadingApostrophe = new RelativeFolderPath("'base");
        var leadingSpace = new RelativeFolderPath(" base");
        var trailingApostrophe = new RelativeFolderPath("base'");
        var trailingSpace = new RelativeFolderPath("base ");
        var plain = new RelativeFolderPath("base");

        RelativeFolderPath[] distinct = [leadingApostrophe, leadingSpace, trailingApostrophe, trailingSpace, plain];
        distinct.Distinct().Should().HaveCount(5);
    }

    [Fact]
    public void RelativeFolderPath_EqualityAndComparison_AreCaseInsensitiveAndOrderRootFirst()
    {
        var docsUpper = new RelativeFolderPath(@"Docs\Sub");
        var docsLower = new RelativeFolderPath(@"docs\sub");
        var alpha = new RelativeFolderPath("Alpha");
        var zebra = new RelativeFolderPath("zebra");

        docsUpper.Should().Be(docsLower);
        docsUpper.GetHashCode().Should().Be(docsLower.GetHashCode());

        var sorted = new[] { zebra, docsLower, RelativeFolderPath.Root, alpha }
            .OrderBy(f => f)
            .ToList();

        sorted.Should().Equal(RelativeFolderPath.Root, alpha, docsLower, zebra);
    }

    [Theory]
    [InlineData(@"C:\Docs")]
    [InlineData("C:Docs")]
    [InlineData(@"  C:\Docs")]
    [InlineData(@"\Docs")]
    [InlineData("/Docs")]
    [InlineData(@"\\nas\share")]
    [InlineData("..")]
    [InlineData(".. ")]
    [InlineData(@"a\..\b")]
    [InlineData("../escape")]
    public void RelativeFolderPath_WhenRootedOrTraversal_ThrowsArgumentException(string invalidPath)
    {
        var act = () => new RelativeFolderPath(invalidPath);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RelativeFolderPath_WhenNull_ThrowsArgumentNullException()
    {
        var act = () => new RelativeFolderPath(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void RelativeFolderPath_CombineWith_WhenRootOrNestedWithEdgeCharacters_PreservesFolderAndFileVerbatim()
    {
        var rootFile = RelativeFilePath.FromScannedPath("'notes.txt");
        var spacedFile = RelativeFilePath.FromScannedPath(" lead.txt");
        var apostropheFolder = new RelativeFolderPath("'base");
        var spacedFolder = new RelativeFolderPath(" base");
        var nestedFolder = new RelativeFolderPath(@"docs\..'");

        RelativeFolderPath.Root.CombineWith(rootFile).Value.Should().Be("'notes.txt");
        apostropheFolder.CombineWith(spacedFile).Value.Should().Be(@"'base\ lead.txt");
        spacedFolder.CombineWith(rootFile).Value.Should().Be(@" base\'notes.txt");
        nestedFolder.CombineWith(RelativeFilePath.FromScannedPath("a.txt")).Value.Should().Be(@"docs\..'\a.txt");

        var actNull = () => apostropheFolder.CombineWith(null!);
        actNull.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ScannedFile_Constructor_WhenValid_AssignsProperties()
    {
        var relativePath = new RelativeFilePath(@"docs\report.pdf");

        var scannedFile = new ScannedFile(relativePath, 2048);

        scannedFile.RelativePath.Should().Be(relativePath);
        scannedFile.SizeInBytes.Should().Be(2048);
    }

    [Fact]
    public void ScannedFile_Constructor_WhenZeroBytes_AllowsZeroSize()
    {
        var scannedFile = new ScannedFile(new RelativeFilePath("empty.txt"), 0);

        scannedFile.SizeInBytes.Should().Be(0);
    }

    [Fact]
    public void ScannedFile_Constructor_WhenInvalidArguments_ThrowsExpectedException()
    {
        var actNullPath = () => new ScannedFile(null!, 100);
        var actNegativeSize = () => new ScannedFile(new RelativeFilePath("file.txt"), -1);

        actNullPath.Should().Throw<ArgumentNullException>();
        actNegativeSize.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void FolderProgressInfo_Constructor_WhenValid_AssignsProperties()
    {
        var folder = new RelativeFolderPath(@"sub\nested");
        var info = new FolderProgressInfo(folder, 1, 2, 100, 200, TimeSpan.FromSeconds(5));

        info.Folder.Should().Be(folder);
        info.Folder.IsRoot.Should().BeFalse();
        info.ProcessedFiles.Should().Be(1);
        info.TotalFiles.Should().Be(2);
        info.ProcessedBytes.Should().Be(100);
        info.TotalBytes.Should().Be(200);
        info.EstimatedRemaining.Should().Be(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void FolderProgressInfo_Constructor_WhenInvalidArguments_ThrowsExpectedException()
    {
        var sub = new RelativeFolderPath("sub");

        var actNullFolder = () => new FolderProgressInfo(null!, 0, 1, 0, 100, null);
        var actNegativeProcessedFiles = () => new FolderProgressInfo(sub, -1, 1, 0, 100, null);
        var actNegativeTotalFiles = () => new FolderProgressInfo(sub, 0, -1, 0, 100, null);
        var actProcessedFilesGreater = () => new FolderProgressInfo(sub, 2, 1, 0, 100, null);
        var actNegativeProcessedBytes = () => new FolderProgressInfo(sub, 0, 1, -1, 100, null);
        var actNegativeTotalBytes = () => new FolderProgressInfo(sub, 0, 1, 0, -1, null);
        var actProcessedBytesGreater = () => new FolderProgressInfo(sub, 0, 1, 200, 100, null);
        var actNegativeEta = () => new FolderProgressInfo(sub, 0, 1, 0, 100, TimeSpan.FromMilliseconds(-1));

        actNullFolder.Should().Throw<ArgumentNullException>();
        actNegativeProcessedFiles.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeTotalFiles.Should().Throw<ArgumentOutOfRangeException>();
        actProcessedFilesGreater.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeProcessedBytes.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeTotalBytes.Should().Throw<ArgumentOutOfRangeException>();
        actProcessedBytesGreater.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeEta.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void MergeProgressUpdate_Constructor_WhenValid_AssignsAllProperties()
    {
        var folder = new FolderProgressInfo(new RelativeFolderPath("sub"), 1, 2, 512, 1024, TimeSpan.FromSeconds(3));
        var file = new RelativeFilePath(@"sub\item.bin");

        var update = new MergeProgressUpdate(
            processedFiles: 3,
            totalFiles: 10,
            processedBytes: 1500,
            totalBytes: 5000,
            elapsed: TimeSpan.FromSeconds(4),
            estimatedRemaining: TimeSpan.FromSeconds(9),
            currentFolder: folder,
            currentFile: file,
            filesMovedDirectly: 2,
            identicalFilesSkipped: 1,
            conflictsQueued: 0,
            errorsOccurred: 0);

        update.ProcessedFiles.Should().Be(3);
        update.TotalFiles.Should().Be(10);
        update.ProcessedBytes.Should().Be(1500);
        update.TotalBytes.Should().Be(5000);
        update.Elapsed.Should().Be(TimeSpan.FromSeconds(4));
        update.EstimatedRemaining.Should().Be(TimeSpan.FromSeconds(9));
        update.CurrentFolder.Should().Be(folder);
        update.CurrentFile.Should().Be(file);
        update.FilesMovedDirectly.Should().Be(2);
        update.IdenticalFilesSkipped.Should().Be(1);
        update.ConflictsQueued.Should().Be(0);
        update.ErrorsOccurred.Should().Be(0);
    }

    [Fact]
    public void MergeProgressUpdate_Constructor_WhenInvalidArguments_ThrowsExpectedException()
    {
        var validFolder = new FolderProgressInfo(new RelativeFolderPath("sub"), 0, 1, 0, 100, null);
        var validFile = new RelativeFilePath(@"sub\a.txt");

        var actNullFolder = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.Zero, null, null!, validFile, 0, 0, 0, 0);
        var actNullFile = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.Zero, null, validFolder, null!, 0, 0, 0, 0);
        var actNegativeProcessedFiles = () => new MergeProgressUpdate(-1, 1, 0, 100, TimeSpan.Zero, null, validFolder, validFile, 0, 0, 0, 0);
        var actNegativeTotalFiles = () => new MergeProgressUpdate(0, -1, 0, 100, TimeSpan.Zero, null, validFolder, validFile, 0, 0, 0, 0);
        var actFilesOverflow = () => new MergeProgressUpdate(2, 1, 0, 100, TimeSpan.Zero, null, validFolder, validFile, 0, 0, 0, 0);
        var actNegativeProcessedBytes = () => new MergeProgressUpdate(0, 1, -1, 100, TimeSpan.Zero, null, validFolder, validFile, 0, 0, 0, 0);
        var actNegativeTotalBytes = () => new MergeProgressUpdate(0, 1, 0, -1, TimeSpan.Zero, null, validFolder, validFile, 0, 0, 0, 0);
        var actBytesOverflow = () => new MergeProgressUpdate(0, 1, 101, 100, TimeSpan.Zero, null, validFolder, validFile, 0, 0, 0, 0);
        var actNegativeElapsed = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.FromSeconds(-1), null, validFolder, validFile, 0, 0, 0, 0);
        var actNegativeEta = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.Zero, TimeSpan.FromSeconds(-1), validFolder, validFile, 0, 0, 0, 0);
        var actNegativeMoved = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.Zero, null, validFolder, validFile, -1, 0, 0, 0);
        var actNegativeIdentical = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.Zero, null, validFolder, validFile, 0, -1, 0, 0);
        var actNegativeConflicts = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.Zero, null, validFolder, validFile, 0, 0, -1, 0);
        var actNegativeErrors = () => new MergeProgressUpdate(0, 1, 0, 100, TimeSpan.Zero, null, validFolder, validFile, 0, 0, 0, -1);

        actNullFolder.Should().Throw<ArgumentNullException>();
        actNullFile.Should().Throw<ArgumentNullException>();
        actNegativeProcessedFiles.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeTotalFiles.Should().Throw<ArgumentOutOfRangeException>();
        actFilesOverflow.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeProcessedBytes.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeTotalBytes.Should().Throw<ArgumentOutOfRangeException>();
        actBytesOverflow.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeElapsed.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeEta.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeMoved.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeIdentical.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeConflicts.Should().Throw<ArgumentOutOfRangeException>();
        actNegativeErrors.Should().Throw<ArgumentOutOfRangeException>();
    }
}
