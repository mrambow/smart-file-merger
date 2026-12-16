namespace SmartFileMerger.Tests.Application;

using FluentAssertions;
using SmartFileMerger.Application;
using SmartFileMerger.Domain.Models;
using Xunit;

public sealed class MergeProgressTrackerTests
{
    [Fact]
    public void GroupByFolder_WhenFilesSpanMultipleFoldersAndRoot_OrdersRootFirstThenAlphabeticalAndMergesCaseInsensitiveFolders()
    {
        var files = new[]
        {
            new ScannedFile(new RelativeFilePath(@"zebra\b.txt"), 50),
            new ScannedFile(new RelativeFilePath(@"Docs\readme.md"), 120),
            new ScannedFile(new RelativeFilePath("alpha.txt"), 10),
            new ScannedFile(new RelativeFilePath(@"docs\API.md"), 200),
            new ScannedFile(new RelativeFilePath(@"Docs\changelog.txt"), 80),
            new ScannedFile(new RelativeFilePath(@"Alpha\one.txt"), 30)
        };

        var batches = MergeProgressTracker.GroupByFolder(files);

        batches.Should().HaveCount(4);

        batches[0].Folder.IsRoot.Should().BeTrue();
        batches[0].Files.Select(f => f.RelativePath.Value).Should().Equal("alpha.txt");
        batches[0].TotalBytes.Should().Be(10);

        batches[1].Folder.Value.Should().Be("Alpha");
        batches[1].Files.Select(f => f.RelativePath.Value).Should().Equal(@"Alpha\one.txt");
        batches[1].TotalBytes.Should().Be(30);

        batches[2].Folder.Value.Should().Be("docs");
        batches[2].Files.Select(f => f.RelativePath.FileName).Should().Equal("API.md", "changelog.txt", "readme.md");
        batches[2].TotalBytes.Should().Be(400);

        batches[3].Folder.Value.Should().Be("zebra");
        batches[3].Files.Select(f => f.RelativePath.Value).Should().Equal(@"zebra\b.txt");
        batches[3].TotalBytes.Should().Be(50);
    }

    [Fact]
    public void GroupByFolder_WhenEmpty_ReturnsEmptyList()
    {
        var batches = MergeProgressTracker.GroupByFolder([]);

        batches.Should().BeEmpty();
    }

    [Fact]
    public void GroupByFolder_WhenFolderNamesContainLeadingOrTrailingApostrophesSpacesOrDotDotSuffix_PreservesDistinctFolders()
    {
        var files = new[]
        {
            new ScannedFile(RelativeFilePath.FromScannedPath(@"docs\..'\g.txt"), 10),
            new ScannedFile(RelativeFilePath.FromScannedPath(@" ..\f.txt"), 15),
            new ScannedFile(RelativeFilePath.FromScannedPath(@"'..\e.txt"), 20),
            new ScannedFile(RelativeFilePath.FromScannedPath(@"base'\c.txt"), 25),
            new ScannedFile(RelativeFilePath.FromScannedPath(@" base\b.txt"), 30),
            new ScannedFile(RelativeFilePath.FromScannedPath(@"'base\a.txt"), 35),
            new ScannedFile(RelativeFilePath.FromScannedPath(@"base\d.txt"), 40)
        };

        var batches = MergeProgressTracker.GroupByFolder(files);

        var expectedOrder = new[]
        {
            " ..",
            " base",
            "'..",
            "'base",
            "base",
            "base'",
            @"docs\..'"
        }
        .OrderBy(static name => new RelativeFolderPath(name))
        .ToArray();

        batches.Should().HaveCount(7);
        batches.Select(b => b.Folder.Value).Should().Equal(expectedOrder);
    }

    [Fact]
    public void BeginAndCompleteFile_AcrossMultipleFolders_TracksOverallAndPerFolderCountersMonotonically()
    {
        var rootFile1 = new ScannedFile(new RelativeFilePath("a.txt"), 100);
        var rootFile2 = new ScannedFile(new RelativeFilePath("b.txt"), 200);
        var subFile1 = new ScannedFile(new RelativeFilePath(@"sub\c.txt"), 300);
        var subFile2 = new ScannedFile(new RelativeFilePath(@"sub\d.txt"), 400);

        var batches = MergeProgressTracker.GroupByFolder([rootFile1, rootFile2, subFile1, subFile2]);
        var currentElapsed = TimeSpan.Zero;
        var tracker = new MergeProgressTracker(batches, () => currentElapsed);

        var beginRoot1 = tracker.BeginFile(batches[0], rootFile1, new MergeLiveCounters(0, 0, 0, 0));
        beginRoot1.ProcessedFiles.Should().Be(0);
        beginRoot1.TotalFiles.Should().Be(4);
        beginRoot1.ProcessedBytes.Should().Be(0);
        beginRoot1.TotalBytes.Should().Be(1000);
        beginRoot1.EstimatedRemaining.Should().BeNull();
        beginRoot1.CurrentFolder.Folder.IsRoot.Should().BeTrue();
        beginRoot1.CurrentFolder.ProcessedFiles.Should().Be(0);
        beginRoot1.CurrentFolder.TotalFiles.Should().Be(2);
        beginRoot1.CurrentFolder.ProcessedBytes.Should().Be(0);
        beginRoot1.CurrentFolder.TotalBytes.Should().Be(300);
        beginRoot1.CurrentFolder.EstimatedRemaining.Should().BeNull();
        beginRoot1.CurrentFile.Should().Be(rootFile1.RelativePath);

        currentElapsed = TimeSpan.FromMilliseconds(100);
        var doneRoot1 = tracker.CompleteFile(batches[0], rootFile1, new MergeLiveCounters(1, 0, 0, 0));
        doneRoot1.ProcessedFiles.Should().Be(1);
        doneRoot1.ProcessedBytes.Should().Be(100);
        doneRoot1.FilesMovedDirectly.Should().Be(1);
        doneRoot1.EstimatedRemaining.Should().NotBeNull().And.BeGreaterThan(TimeSpan.Zero);
        doneRoot1.CurrentFolder.ProcessedFiles.Should().Be(1);
        doneRoot1.CurrentFolder.ProcessedBytes.Should().Be(100);
        doneRoot1.CurrentFolder.EstimatedRemaining.Should().NotBeNull().And.BeGreaterThan(TimeSpan.Zero);

        currentElapsed = TimeSpan.FromMilliseconds(200);
        var doneRoot2 = tracker.CompleteFile(batches[0], rootFile2, new MergeLiveCounters(1, 1, 0, 0));
        doneRoot2.ProcessedFiles.Should().Be(2);
        doneRoot2.ProcessedBytes.Should().Be(300);
        doneRoot2.IdenticalFilesSkipped.Should().Be(1);
        doneRoot2.EstimatedRemaining.Should().NotBeNull().And.BeGreaterThan(TimeSpan.Zero);
        doneRoot2.CurrentFolder.ProcessedFiles.Should().Be(2);
        doneRoot2.CurrentFolder.ProcessedBytes.Should().Be(300);
        doneRoot2.CurrentFolder.EstimatedRemaining.Should().Be(TimeSpan.Zero);

        var beginSub1 = tracker.BeginFile(batches[1], subFile1, new MergeLiveCounters(1, 1, 0, 0));
        beginSub1.ProcessedFiles.Should().Be(2);
        beginSub1.CurrentFolder.Folder.IsRoot.Should().BeFalse();
        beginSub1.CurrentFolder.Folder.Value.Should().Be("sub");
        beginSub1.CurrentFolder.ProcessedFiles.Should().Be(0);
        beginSub1.CurrentFolder.TotalFiles.Should().Be(2);
        beginSub1.CurrentFolder.ProcessedBytes.Should().Be(0);
        beginSub1.CurrentFolder.TotalBytes.Should().Be(700);
        beginSub1.CurrentFolder.EstimatedRemaining.Should().NotBeNull().And.BeGreaterThan(TimeSpan.Zero);

        currentElapsed = TimeSpan.FromMilliseconds(350);
        tracker.CompleteFile(batches[1], subFile1, new MergeLiveCounters(1, 1, 1, 0));

        currentElapsed = TimeSpan.FromMilliseconds(500);
        var doneSub2 = tracker.CompleteFile(batches[1], subFile2, new MergeLiveCounters(1, 1, 1, 1));
        doneSub2.ProcessedFiles.Should().Be(4);
        doneSub2.ProcessedBytes.Should().Be(1000);
        doneSub2.ConflictsQueued.Should().Be(1);
        doneSub2.ErrorsOccurred.Should().Be(1);
        doneSub2.EstimatedRemaining.Should().Be(TimeSpan.Zero);
        doneSub2.CurrentFolder.ProcessedFiles.Should().Be(2);
        doneSub2.CurrentFolder.ProcessedBytes.Should().Be(700);
        doneSub2.CurrentFolder.EstimatedRemaining.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void BeginFile_WhenSameFolderPassedAsDistinctValueEqualBatch_PreservesFolderProgress()
    {
        var file1 = new ScannedFile(new RelativeFilePath(@"docs\a.txt"), 100);
        var file2 = new ScannedFile(new RelativeFilePath(@"docs\b.txt"), 200);
        var batch1 = new FolderFileBatch(new RelativeFolderPath("docs"), [file1, file2]);
        var batch2 = new FolderFileBatch(new RelativeFolderPath("DOCS"), [file1, file2]);

        var elapsed = TimeSpan.FromMilliseconds(50);
        var tracker = new MergeProgressTracker([batch1], () => elapsed);
        tracker.CompleteFile(batch1, file1, default);

        var secondBegin = tracker.BeginFile(batch2, file2, default);

        secondBegin.CurrentFolder.ProcessedFiles.Should().Be(1);
        secondBegin.CurrentFolder.ProcessedBytes.Should().Be(100);
    }

    [Fact]
    public void CompleteFile_WhenMixedSmallAndLargeFiles_HybridEtaAccountsForRemainingByteVolume()
    {
        var small1 = new ScannedFile(new RelativeFilePath("s1.txt"), 1024);
        var small2 = new ScannedFile(new RelativeFilePath("s2.txt"), 1024);
        var large = new ScannedFile(new RelativeFilePath("video.mkv"), 10L * 1024L * 1024L);
        var batches = MergeProgressTracker.GroupByFolder([small1, small2, large]);

        var elapsed = TimeSpan.Zero;
        var tracker = new MergeProgressTracker(batches, () => elapsed);

        elapsed = TimeSpan.FromMilliseconds(100);
        tracker.CompleteFile(batches[0], small1, default);

        elapsed = TimeSpan.FromMilliseconds(200);
        var afterSmallFiles = tracker.CompleteFile(batches[0], small2, default);

        afterSmallFiles.EstimatedRemaining.Should().NotBeNull();
        afterSmallFiles.EstimatedRemaining!.Value.Should().BeGreaterThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void CompleteFile_WhenSubWindowFollowedByEmaWindow_UsesCumulativeFallbackThenEma()
    {
        var file1 = new ScannedFile(new RelativeFilePath("1.bin"), 0);
        var file2 = new ScannedFile(new RelativeFilePath("2.bin"), 0);
        var file3 = new ScannedFile(new RelativeFilePath("3.bin"), 0);
        var batches = MergeProgressTracker.GroupByFolder([file1, file2, file3]);

        var elapsed = TimeSpan.Zero;
        var tracker = new MergeProgressTracker(batches, () => elapsed);

        elapsed = TimeSpan.FromMilliseconds(10);
        var afterSubWindow = tracker.CompleteFile(batches[0], file1, default);

        elapsed = TimeSpan.FromMilliseconds(80);
        var afterEmaWindow = tracker.CompleteFile(batches[0], file2, default);

        afterSubWindow.EstimatedRemaining.Should().BeCloseTo(TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(1));
        afterEmaWindow.EstimatedRemaining.Should().BeCloseTo(TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public void CompleteFile_WhenElapsedZeroOrNegative_ClampsElapsedAndReturnsNullEta()
    {
        var file1 = new ScannedFile(new RelativeFilePath("a.txt"), 100);
        var file2 = new ScannedFile(new RelativeFilePath("b.txt"), 100);
        var batches = MergeProgressTracker.GroupByFolder([file1, file2]);

        var elapsed = TimeSpan.FromSeconds(-5);
        var tracker = new MergeProgressTracker(batches, () => elapsed);

        var update = tracker.CompleteFile(batches[0], file1, default);

        update.Elapsed.Should().Be(TimeSpan.Zero);
        update.EstimatedRemaining.Should().BeNull();
        update.CurrentFolder.EstimatedRemaining.Should().BeNull();
    }

    [Fact]
    public void CompleteFile_WhenThroughputVerySlow_CapsEstimatedRemainingAt999Hours()
    {
        var slowSmall = new ScannedFile(new RelativeFilePath("01_slow.txt"), 0);
        var huge = new ScannedFile(new RelativeFilePath("02_huge.iso"), 10L * 1024L * 1024L * 1024L);
        var batches = MergeProgressTracker.GroupByFolder([slowSmall, huge]);

        var elapsed = TimeSpan.Zero;
        var tracker = new MergeProgressTracker(batches, () => elapsed);

        elapsed = TimeSpan.FromSeconds(100);
        var update = tracker.CompleteFile(batches[0], slowSmall, default);

        update.EstimatedRemaining.Should().Be(TimeSpan.FromHours(999));
        update.CurrentFolder.EstimatedRemaining.Should().Be(TimeSpan.FromHours(999));
    }

    [Fact]
    public void GroupByFolder_AndTracker_WhenByteSizesNearLongMaxValue_SaturatesWithoutOverflow()
    {
        var huge1 = new ScannedFile(new RelativeFilePath("sparse1.img"), long.MaxValue - 10);
        var huge2 = new ScannedFile(new RelativeFilePath("sparse2.img"), long.MaxValue - 10);

        var batches = MergeProgressTracker.GroupByFolder([huge1, huge2]);
        var elapsed = TimeSpan.FromSeconds(1);
        var tracker = new MergeProgressTracker(batches, () => elapsed);

        batches[0].TotalBytes.Should().Be(long.MaxValue);

        var first = tracker.CompleteFile(batches[0], huge1, default);
        elapsed = TimeSpan.FromSeconds(2);
        var second = tracker.CompleteFile(batches[0], huge2, default);

        first.TotalBytes.Should().Be(long.MaxValue);
        first.ProcessedBytes.Should().Be(long.MaxValue - 10);
        second.ProcessedBytes.Should().Be(long.MaxValue);
        second.CurrentFolder.ProcessedBytes.Should().Be(long.MaxValue);
        second.EstimatedRemaining.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void CompleteFile_WhenAllFilesAreZeroBytes_ComputesEtaViaMetadataOverheadWithoutDivisionByZero()
    {
        var emptyFiles = Enumerable.Range(1, 4)
            .Select(i => new ScannedFile(new RelativeFilePath($"empty_{i}.txt"), 0))
            .ToList();
        var batches = MergeProgressTracker.GroupByFolder(emptyFiles);

        var elapsed = TimeSpan.Zero;
        var tracker = new MergeProgressTracker(batches, () => elapsed);

        elapsed = TimeSpan.FromMilliseconds(100);
        var afterFirst = tracker.CompleteFile(batches[0], emptyFiles[0], default);

        afterFirst.EstimatedRemaining.Should().BeCloseTo(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(1));
        afterFirst.CurrentFolder.EstimatedRemaining.Should().BeCloseTo(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public void GuardClauses_WhenArgumentsAreNull_ThrowArgumentNullException()
    {
        var file = new ScannedFile(new RelativeFilePath(@"sub\a.txt"), 10);
        var validBatch = new FolderFileBatch(new RelativeFolderPath("sub"), [file]);
        var tracker = new MergeProgressTracker([validBatch]);

        var actBatchNullFolder = () => new FolderFileBatch(null!, [file]);
        var actBatchNullFiles = () => new FolderFileBatch(RelativeFolderPath.Root, null!);
        var actBatchNullElement = () => new FolderFileBatch(RelativeFolderPath.Root, [file, null!]);
        var actGroupNull = () => MergeProgressTracker.GroupByFolder(null!);
        var actCtorNull = () => new MergeProgressTracker(null!);
        var actBeginBatchNull = () => tracker.BeginFile(null!, file, default);
        var actBeginFileNull = () => tracker.BeginFile(validBatch, null!, default);
        var actCompleteBatchNull = () => tracker.CompleteFile(null!, file, default);
        var actCompleteFileNull = () => tracker.CompleteFile(validBatch, null!, default);

        actBatchNullFolder.Should().Throw<ArgumentNullException>();
        actBatchNullFiles.Should().Throw<ArgumentNullException>();
        actBatchNullElement.Should().Throw<ArgumentNullException>();
        actGroupNull.Should().Throw<ArgumentNullException>();
        actCtorNull.Should().Throw<ArgumentNullException>();
        actBeginBatchNull.Should().Throw<ArgumentNullException>();
        actBeginFileNull.Should().Throw<ArgumentNullException>();
        actCompleteBatchNull.Should().Throw<ArgumentNullException>();
        actCompleteFileNull.Should().Throw<ArgumentNullException>();
    }
}
