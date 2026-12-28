namespace SmartFileMerger.Tests.Presentation;

using FluentAssertions;
using NSubstitute;
using Spectre.Console.Testing;
using SmartFileMerger.Domain.Interfaces;
using SmartFileMerger.Domain.Models;
using SmartFileMerger.Presentation;
using Xunit;

public class SpectreConsoleUserInterfaceTests
{
    private readonly TestConsole _console;
    private readonly IFileSystemService _fileSystem;
    private readonly SpectreConsoleUserInterface _sut;

    public SpectreConsoleUserInterfaceTests()
    {
        _console = new TestConsole();
        _console.Profile.Width = 120;
        _console.Profile.Capabilities.Interactive = true;
        _fileSystem = Substitute.For<IFileSystemService>();
        _sut = new SpectreConsoleUserInterface(_console, _fileSystem);
    }

    #region ShowHeader Tests

    [Fact]
    public void ShowHeader_WhenCalled_RendersAppTitleAndSubtitle()
    {
        // Act
        _sut.ShowHeader();

        // Assert
        _console.Output.Should().NotBeNullOrWhiteSpace();
        _console.Output.Should().Contain("Intelligenter Verzeichnis-Merger");
    }

    #endregion

    #region ShowUpdateNotice Tests

    [Fact]
    public void ShowUpdateNotice_WhenCalled_RendersPanelWithVersionUrlAndWingetUpgradeCommand()
    {
        // Arrange
        const string version = "2.1.0";
        const string url = "https://github.com/mrambow/smart-file-merger/releases/tag/v2.1.0";

        // Act
        _sut.ShowUpdateNotice(version, url);

        // Assert
        _console.Output.Should().Contain("2.1.0");
        _console.Output.Should().Contain(url);
        _console.Output.Should().Contain("Update verfügbar");
        _console.Output.Should().Contain("winget upgrade Circularis.SmartFileMerger");
    }

    [Theory]
    [InlineData(null, "https://github.com")]
    [InlineData("", "https://github.com")]
    [InlineData("   ", "https://github.com")]
    [InlineData("1.0.0", null)]
    [InlineData("1.0.0", "")]
    [InlineData("1.0.0", "   ")]
    public void ShowUpdateNotice_WhenInvalidArguments_ThrowsArgumentException(string? version, string? url)
    {
        // Act
        var act = () => _sut.ShowUpdateNotice(version!, url!);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    #endregion

    #region ShowInfo / ShowWarning / ShowError Tests

    [Fact]
    public void ShowInfo_WhenCalled_EscapesMarkupAndOutputsBlueInfo()
    {
        // Arrange
        const string message = "Vorgang [Test] erfolgreich!";

        // Act
        _sut.ShowInfo(message);

        // Assert
        _console.Output.Should().Contain("[INFO]");
        _console.Output.Should().Contain("Vorgang [Test] erfolgreich!");
    }

    [Fact]
    public void ShowWarning_WhenCalled_EscapesMarkupAndOutputsYellowWarn()
    {
        // Arrange
        const string message = "Achtung vor [Sonderzeichen]!";

        // Act
        _sut.ShowWarning(message);

        // Assert
        _console.Output.Should().Contain("[WARN]");
        _console.Output.Should().Contain("Achtung vor [Sonderzeichen]!");
    }

    [Fact]
    public void ShowError_WhenCalled_EscapesMarkupAndOutputsRedError()
    {
        // Arrange
        const string message = "Fehler bei [Datei 1] aufgetreten.";

        // Act
        _sut.ShowError(message);

        // Assert
        _console.Output.Should().Contain("[ERROR]");
        _console.Output.Should().Contain("Fehler bei [Datei 1] aufgetreten.");
    }

    #endregion

    #region ConfirmMerge Tests

    [Fact]
    public void ConfirmMerge_WhenUserConfirms_RendersSummaryTableAndReturnsTrue()
    {
        // Arrange
        var source = new DirectoryRoot(@"C:\Source");
        var target = new DirectoryRoot(@"C:\Target");
        _console.Input.PushTextWithEnter("y");

        // Act
        var result = _sut.ConfirmMerge(source, target, isDryRun: false);

        // Assert
        result.Should().BeTrue();
        _console.Output.Should().Contain(@"C:\Source");
        _console.Output.Should().Contain(@"C:\Target");
        _console.Output.Should().Contain("Normal");
        _console.Output.Should().Contain("Möchtest du den Vorgang jetzt starten?");
    }

    [Fact]
    public void ConfirmMerge_WhenUserDeclines_RendersSimulationModeAndReturnsFalse()
    {
        // Arrange
        var source = new DirectoryRoot(@"C:\Source");
        var target = new DirectoryRoot(@"C:\Target");
        _console.Input.PushTextWithEnter("n");

        // Act
        var result = _sut.ConfirmMerge(source, target, isDryRun: true);

        // Assert
        result.Should().BeFalse();
        _console.Output.Should().Contain("Simulation (Dry-Run)");
    }

    #endregion

    #region RunWithStatus & RunWithProgress Tests

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RunWithStatus_WhenMessageInvalid_ThrowsArgumentException(string? invalidMessage)
    {
        var act = () => _sut.RunWithStatus(invalidMessage!, () => { });

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RunWithStatus_WhenWorkNull_ThrowsArgumentNullException()
    {
        var act = () => _sut.RunWithStatus("Scanne …", null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void RunWithStatus_WhenExecuted_ExecutesActionAndEscapesStatusMarkup()
    {
        var executed = false;

        _sut.RunWithStatus("Scanne [Quellverzeichnis] …", () => executed = true);

        executed.Should().BeTrue();
        _console.Output.Should().Contain("Scanne [Quellverzeichnis]");
    }

    [Fact]
    public void RunWithProgress_WhenExecuted_RendersOverallAndFolderMetricsEtasAndStatusFooter()
    {
        var rootFolder = new FolderProgressInfo(RelativeFolderPath.Root, 1, 2, 512L * 1024L, 1024L * 1024L, TimeSpan.FromSeconds(5));
        var rootUpdate = new MergeProgressUpdate(
            processedFiles: 1,
            totalFiles: 5800,
            processedBytes: 512L * 1024L,
            totalBytes: 2L * 1024L * 1024L * 1024L,
            elapsed: TimeSpan.FromSeconds(74),
            estimatedRemaining: TimeSpan.FromSeconds(222),
            currentFolder: rootFolder,
            currentFile: new RelativeFilePath("readme.txt"),
            filesMovedDirectly: 1,
            identicalFilesSkipped: 0,
            conflictsQueued: 0,
            errorsOccurred: 0);

        var subFolder = new FolderProgressInfo(new RelativeFolderPath(@"Urlaub\2025"), 18, 45, 128L * 1024L * 1024L, 210L * 1024L * 1024L, TimeSpan.FromSeconds(9));
        var subUpdate = new MergeProgressUpdate(
            processedFiles: 1420,
            totalFiles: 5800,
            processedBytes: 412L * 1024L * 1024L,
            totalBytes: 2L * 1024L * 1024L * 1024L,
            elapsed: TimeSpan.FromSeconds(74),
            estimatedRemaining: TimeSpan.FromSeconds(222),
            currentFolder: subFolder,
            currentFile: new RelativeFilePath(@"Urlaub\2025\strand.jpg"),
            filesMovedDirectly: 1400,
            identicalFilesSkipped: 15,
            conflictsQueued: 4,
            errorsOccurred: 1);

        _sut.RunWithProgress(report =>
        {
            report(rootUpdate);
            report(subUpdate);
        });

        _console.Output.Should().Contain("Gesamt");
        _console.Output.Should().Contain("(Stammverzeichnis)");
        _console.Output.Should().Contain(@"Urlaub\2025");
        _console.Output.Should().Contain("1.420 / 5.800 Dateien");
        _console.Output.Should().Contain("18 / 45 Dateien");
        _console.Output.Should().Contain("01:14 | ETA 03:42");
        _console.Output.Should().Contain("ETA 00:09");
        _console.Output.Should().Contain("strand.jpg");
        _console.Output.Should().Contain("Verschoben: 1.400");
        _console.Output.Should().Contain("Duplikate: 15");
        _console.Output.Should().Contain("Konflikte: 4");
        _console.Output.Should().Contain("Fehler: 1");
    }

    [Fact]
    public void RunWithProgress_WhenEtaIsNull_RendersMissingEtaPlaceholder()
    {
        var folder = new FolderProgressInfo(new RelativeFolderPath("docs"), 0, 3, 0, 1024, null);
        var update = new MergeProgressUpdate(
            0, 3, 0, 1024, TimeSpan.Zero, null,
            folder, new RelativeFilePath(@"docs\a.txt"), 0, 0, 0, 0);

        _sut.RunWithProgress(report => report(update));

        _console.Output.Should().Contain("00:00 | ETA --:--");
        _console.Output.Should().Contain("ETA --:--");
    }

    [Fact]
    public void RunWithProgress_WhenDurationsExceedOneHourAndHundredHours_FormatsHoursMinutesSeconds()
    {
        var folder = new FolderProgressInfo(new RelativeFolderPath("big"), 1, 2, 100, 200, TimeSpan.FromHours(120));
        var update = new MergeProgressUpdate(
            1, 2, 100, 200,
            elapsed: new TimeSpan(1, 5, 9),
            estimatedRemaining: TimeSpan.FromHours(120),
            currentFolder: folder,
            currentFile: new RelativeFilePath(@"big\archive.iso"),
            0, 0, 0, 0);

        _sut.RunWithProgress(report => report(update));

        _console.Output.Should().Contain("01:05:09 | ETA 120:00:00");
        _console.Output.Should().Contain("ETA 120:00:00");
    }

    [Fact]
    public void RunWithProgress_WhenFolderSwitchesFromLargeFinishedFolderToSmallNewFolder_DoesNotShowHundredPercentForNewFolder()
    {
        var largeFinished = new FolderProgressInfo(new RelativeFolderPath("large"), 50, 50, 5000, 5000, TimeSpan.Zero);
        var smallStarted = new FolderProgressInfo(new RelativeFolderPath("small"), 0, 2, 0, 200, TimeSpan.FromSeconds(1));

        _sut.RunWithProgress(report =>
        {
            report(new MergeProgressUpdate(50, 52, 5000, 5200, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1),
                largeFinished, new RelativeFilePath(@"large\50.txt"), 50, 0, 0, 0));
            report(new MergeProgressUpdate(50, 52, 5000, 5200, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1),
                smallStarted, new RelativeFilePath(@"small\1.txt"), 50, 0, 0, 0));
        });

        var lines = _console.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var smallFolderLines = lines.Where(line => line.Contains("Ordner: small")).ToList();
        var overallLines = lines.Where(line => line.Contains("Gesamt")).ToList();

        smallFolderLines.Should().NotBeEmpty();
        smallFolderLines.Should().AllSatisfy(line =>
        {
            line.Should().Contain("0%");
            line.Should().Contain("0 / 2 Dateien");
            line.Should().NotContain("100%");
        });

        overallLines.Should().NotBeEmpty();
        overallLines[^1].Should().Contain("96%");
        overallLines[^1].Should().Contain("50 / 52 Dateien");
    }

    [Fact]
    public void RunWithProgress_WhenPathsContainMarkupBracketsAndExceedWidth_EscapesAndEllipsizesCleanly()
    {
        var longBracketFolder = @"SehrLangerUebergeordneterOrdner\Unterprojekt\Fotos [2025]";
        var longBracketFile = new RelativeFilePath($@"{longBracketFolder}\konzert_aufnahme_live_mix_2025 [remastered].flac");
        var folder = new FolderProgressInfo(new RelativeFolderPath(longBracketFolder), 1, 1, 1024, 1024, TimeSpan.Zero);
        var update = new MergeProgressUpdate(
            1, 1, 1024, 1024, TimeSpan.FromSeconds(1), TimeSpan.Zero,
            folder, longBracketFile, 1, 0, 0, 0);

        var act = () => _sut.RunWithProgress(report => report(update));

        act.Should().NotThrow();
        _console.Output.Should().Contain("…");
        _console.Output.Should().Contain("[2025]");
        _console.Output.Should().Contain(".flac");
    }

    [Fact]
    public void RunWithProgress_WhenPathsContainSingleSegmentOverlengthExtensionlessOrEmojiSurrogates_PreservesValidUtf16()
    {
        var singleSegmentFolder = new RelativeFolderPath("Fotos_🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️");
        var emojiFile = new RelativeFilePath(@"Fotos_🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️\aufnahme_live_mix_2025_🎵🎵🎵🎵🎵_remastered.flac");
        var extensionlessFile = new RelativeFilePath(@"Fotos_🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️🏝️\dateiname_ohne_jegliche_dateiendung_der_deutlich_laenger_als_36_zeichen_ist");

        _sut.RunWithProgress(report =>
        {
            report(new MergeProgressUpdate(1, 2, 100, 200, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1),
                new FolderProgressInfo(singleSegmentFolder, 1, 2, 100, 200, TimeSpan.FromSeconds(1)),
                emojiFile, 1, 0, 0, 0));
            report(new MergeProgressUpdate(2, 2, 200, 200, TimeSpan.FromSeconds(2), TimeSpan.Zero,
                new FolderProgressInfo(singleSegmentFolder, 2, 2, 200, 200, TimeSpan.Zero),
                extensionlessFile, 2, 0, 0, 0));
        });

        HasUnpairedSurrogate(_console.Output).Should().BeFalse();
        _console.Output.Should().Contain(".flac");
        _console.Output.Should().Contain("…");
    }

    [Fact]
    public void RunWithProgress_WhenPathsContainAnsiControlCharsOrBidiOverrides_SanitizesUnsafeCharacters()
    {
        var unsafeFolder = new RelativeFolderPath("Ordner\x1b[31m\r\n");
        var unsafeFile = new RelativeFilePath("bericht_\u202Efdp.exe");
        var folder = new FolderProgressInfo(unsafeFolder, 1, 1, 100, 100, TimeSpan.Zero);
        var update = new MergeProgressUpdate(
            1, 1, 100, 100, TimeSpan.FromSeconds(1), TimeSpan.Zero,
            folder, unsafeFile, 1, 0, 0, 0);

        _sut.RunWithProgress(report => report(update));

        _console.Output.Should().NotContain("\x1b");
        _console.Output.Should().NotContain("\u202E");
        _console.Output.Should().Contain("\uFFFD");
    }

    [Fact]
    public void RunWithProgress_WhenNoUpdatesEmitted_CompletesWithoutThrowing()
    {
        var act = () => _sut.RunWithProgress(_ => { });

        act.Should().NotThrow();
    }

    [Fact]
    public void RunWithProgress_WhenWarningLoggedInsideProgress_DoesNotThrowReentrancyOrLockingError()
    {
        var folder = new FolderProgressInfo(RelativeFolderPath.Root, 1, 1, 100, 100, TimeSpan.Zero);
        var update = new MergeProgressUpdate(
            1, 1, 100, 100, TimeSpan.FromSeconds(1), TimeSpan.Zero,
            folder, new RelativeFilePath("locked.txt"), 0, 0, 0, 1);

        var act = () => _sut.RunWithProgress(report =>
        {
            _sut.ShowWarning("Fehler bei Datei 'locked.txt': Locked");
            report(update);
        });

        act.Should().NotThrow();
        _console.Output.Should().Contain("Fehler bei Datei 'locked.txt': Locked");
    }

    private static bool HasUnpairedSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                {
                    return true;
                }

                i++;
                continue;
            }

            if (char.IsLowSurrogate(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region PromptForNewFileName Tests

    [Fact]
    public void PromptForNewFileName_WhenUserInputProvided_ReturnsTrimmedInput()
    {
        // Arrange
        _console.Input.PushTextWithEnter("  new_document.pdf  ");

        // Act
        var result = _sut.PromptForNewFileName("default.pdf", "Neuer Name:");

        // Assert
        result.Should().Be("new_document.pdf");
    }

    [Fact]
    public void PromptForNewFileName_WhenUserInputBlank_ReturnsDefaultFileName()
    {
        // Arrange
        _console.Input.PushTextWithEnter("");

        // Act
        var result = _sut.PromptForNewFileName("fallback.pdf", "Neuer Name:");

        // Assert
        result.Should().Be("fallback.pdf");
    }

    [Fact]
    public void PromptForNewFileName_WhenDefaultFileNameContainsBrackets_RendersSafelyWithoutThrowing()
    {
        _console.Input.PushTextWithEnter("");

        var result = _sut.PromptForNewFileName("Foto [2025].jpg", "Neuer Name:");

        result.Should().Be("Foto [2025].jpg");
        _console.Output.Should().Contain("Foto [2025].jpg");
        _console.Output.Should().NotContain("[[2025]]");
    }

    [Fact]
    public void PromptForNewFileName_WhenDefaultHasLeadingSpaceAndUserPressesEnter_PreservesLeadingSpace()
    {
        const string defaultName = " leading_from_source.txt";
        _console.Input.PushTextWithEnter(string.Empty);

        var result = _sut.PromptForNewFileName(defaultName, "Neuer Name:");

        result.Should().Be(defaultName);
    }

    #endregion

    #region PromptForCustomTargetFilePath Tests

    [Fact]
    public void PromptForCustomTargetFilePath_WhenUserInputWithQuotes_ReturnsStrippedPath()
    {
        // Arrange
        _console.Input.PushTextWithEnter("\"C:\\NewTarget\\custom.txt\"");

        // Act
        var result = _sut.PromptForCustomTargetFilePath(@"C:\Target\default.txt");

        // Assert
        result.Should().Be(@"C:\NewTarget\custom.txt");
    }

    [Fact]
    public void PromptForCustomTargetFilePath_WhenUserInputEmpty_ReturnsDefaultFullPath()
    {
        // Arrange
        _console.Input.PushTextWithEnter("");

        // Act
        var result = _sut.PromptForCustomTargetFilePath(@"C:\Target\default.txt");

        // Assert
        result.Should().Be(@"C:\Target\default.txt");
    }

    [Fact]
    public void PromptForCustomTargetFilePath_WhenDefaultPathContainsBrackets_RendersSafelyWithoutThrowing()
    {
        const string defaultPath = @"C:\Target\Fotos [2025]\bild [1].jpg";
        _console.Input.PushTextWithEnter("");

        var result = _sut.PromptForCustomTargetFilePath(defaultPath);

        result.Should().Be(defaultPath);
        _console.Output.Should().Contain(defaultPath);
        _console.Output.Should().NotContain("[[2025]]");
    }

    [Theory]
    [InlineData(@"C:\Target\'base\file_backup_20260101.txt'", "", @"C:\Target\'base\file_backup_20260101.txt'")]
    [InlineData(@"C:\Target\default.txt", @"  C:\Target\'base\custom.txt'  ", @"C:\Target\'base\custom.txt'")]
    public void PromptForCustomTargetFilePath_WhenDefaultOrUnquotedInputEndsWithApostrophe_PreservesApostrophe(
        string defaultPath,
        string userInput,
        string expected)
    {
        _console.Input.PushTextWithEnter(userInput);

        var result = _sut.PromptForCustomTargetFilePath(defaultPath);

        result.Should().Be(expected);
    }

    #endregion

    #region DisplayMergeSummary Tests

    [Fact]
    public void DisplayMergeSummary_WhenNormalExecution_RendersAllMetricsAndNormalBadge()
    {
        // Arrange
        var summary = new MergeSummary(
            TotalFilesScanned: 100,
            FilesMovedDirectly: 80,
            IdenticalFilesSkipped: 10,
            ConflictsResolved: 8,
            ConflictsSkipped: 2,
            ErrorsOccurred: 0,
            ElapsedDuration: TimeSpan.FromSeconds(3.45),
            IsDryRun: false);

        // Act
        _sut.DisplayMergeSummary(summary);

        // Assert
        _console.Output.Should().Contain("Normal");
        _console.Output.Should().Contain("100");
        _console.Output.Should().Contain("80");
        _console.Output.Should().Contain("10");
        _console.Output.Should().Contain("8");
        _console.Output.Should().Contain("2");
        _console.Output.Should().Contain("3.45 s");
    }

    [Fact]
    public void DisplayMergeSummary_WhenSimulationWithErrors_RendersSimulationBadgeAndErrorCount()
    {
        // Arrange
        var summary = new MergeSummary(
            TotalFilesScanned: 50,
            FilesMovedDirectly: 30,
            IdenticalFilesSkipped: 5,
            ConflictsResolved: 5,
            ConflictsSkipped: 0,
            ErrorsOccurred: 3,
            ElapsedDuration: TimeSpan.FromSeconds(1.20),
            IsDryRun: true);

        // Act
        _sut.DisplayMergeSummary(summary);

        // Assert
        _console.Output.Should().Contain("Simulation (--dry-run)");
        _console.Output.Should().Contain("3");
    }

    #endregion

    #region WaitForExitConfirmation Tests

    [Fact]
    public void WaitForExitConfirmation_WhenConsoleIsInteractive_RendersPromptAndConsumesKeyPress()
    {
        // Arrange
        _console.Input.PushKey(ConsoleKey.Enter);

        // Act
        _sut.WaitForExitConfirmation();

        // Assert
        _console.Output.Should().Contain("Drücke eine beliebige Taste zum Beenden …");
        _console.Input.IsKeyAvailable().Should().BeFalse();
    }

    [Fact]
    public void WaitForExitConfirmation_WhenConsoleIsNonInteractive_ReturnsImmediatelyWithoutOutputOrBlocking()
    {
        // Arrange
        _console.Profile.Capabilities.Interactive = false;

        // Act
        var act = () => _sut.WaitForExitConfirmation();

        // Assert
        act.Should().NotThrow();
        _console.Output.Should().BeEmpty();
    }

    #endregion

    #region PromptForConflictResolution Tests

    [Fact]
    public void PromptForConflictResolution_WhenStrategySelected_DisplaysDiffTableAndReturnsStrategy()
    {
        // Arrange
        var strategy1 = Substitute.For<IConflictResolutionStrategy>();
        strategy1.DisplayName.Returns("Strategie 1: Überschreiben");
        var strategy2 = Substitute.For<IConflictResolutionStrategy>();
        strategy2.DisplayName.Returns("Strategie 2: Überspringen");

        var relativePath = new RelativeFilePath("documents/report.docx");
        var sourceFile = new FileMetadata(@"C:\Source\documents\report.docx", 2048, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow);
        var targetFile = new FileMetadata(@"C:\Target\documents\report.docx", 1024, DateTime.UtcNow.AddDays(-2), DateTime.UtcNow.AddHours(-3));
        var conflict = new FileConflict(relativePath, sourceFile, targetFile);

        _console.Input.PushKey(ConsoleKey.Enter);

        // Act
        var result = _sut.PromptForConflictResolution(conflict, 1, 1, new[] { strategy1, strategy2 });

        // Assert
        result.Should().Be(strategy1);
        _console.Output.Should().Contain(conflict.RelativePath.Value);
        _console.Output.Should().Contain("Konflikt 1 von 1");
        _console.Output.Should().Contain("Dateigröße");
        _console.Output.Should().Contain("Änderungsdatum");
        _console.Output.Should().Contain("Quelle größer");
    }

    [Fact]
    public void PromptForConflictResolution_WhenTargetIsNewerAndLarger_DisplaysTargetHighlighted()
    {
        // Arrange
        var strategy = Substitute.For<IConflictResolutionStrategy>();
        strategy.DisplayName.Returns("Skip");

        var relativePath = new RelativeFilePath("photo.jpg");
        var sourceFile = new FileMetadata(@"C:\Source\photo.jpg", 1000, DateTime.UtcNow.AddDays(-2), DateTime.UtcNow.AddDays(-2));
        var targetFile = new FileMetadata(@"C:\Target\photo.jpg", 5000, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(-1));
        var conflict = new FileConflict(relativePath, sourceFile, targetFile);

        _console.Input.PushKey(ConsoleKey.Enter);

        // Act
        var result = _sut.PromptForConflictResolution(conflict, 1, 5, new[] { strategy });

        // Assert
        result.Should().Be(strategy);
        _console.Output.Should().Contain("Ziel größer");
        _console.Output.Should().Contain("Ziel neuer");
    }

    [Fact]
    public void PromptForConflictResolution_WhenIdenticalMetadata_DisplaysIdenticalStatus()
    {
        // Arrange
        var strategy = Substitute.For<IConflictResolutionStrategy>();
        strategy.DisplayName.Returns("Skip");

        var timestamp = DateTime.UtcNow;
        var relativePath = new RelativeFilePath("data.csv");
        var sourceFile = new FileMetadata(@"C:\Source\data.csv", 4096, timestamp.AddHours(-1), timestamp);
        var targetFile = new FileMetadata(@"C:\Target\data.csv", 4096, timestamp.AddHours(-2), timestamp);
        var conflict = new FileConflict(relativePath, sourceFile, targetFile);

        _console.Input.PushKey(ConsoleKey.Enter);

        // Act
        var result = _sut.PromptForConflictResolution(conflict, 2, 3, new[] { strategy });

        // Assert
        result.Should().Be(strategy);
        _console.Output.Should().Contain("Identisch");
    }

    #endregion

    #region PromptConfiguration Tests

    [Fact]
    public void PromptConfiguration_WhenValidInputsProvided_ReturnsConfiguredTuple()
    {
        // Arrange
        _fileSystem.DirectoryExists(@"C:\Source").Returns(true);
        _fileSystem.DirectoryExists(@"C:\Target").Returns(true);

        _console.Input.PushTextWithEnter("\"C:\\Source\"");
        _console.Input.PushTextWithEnter("\"C:\\Target\"");
        _console.Input.PushKey(ConsoleKey.Enter); // Normal mode

        // Act
        var (source, target, isDryRun) = _sut.PromptConfiguration();

        // Assert
        source.FullPath.Should().Be(@"C:\Source");
        target.FullPath.Should().Be(@"C:\Target");
        isDryRun.Should().BeFalse();
    }

    [Fact]
    public void PromptConfiguration_WhenTargetDoesNotExistAndUserConfirms_CreatesDirectoryAndReturnsDryRun()
    {
        // Arrange
        _fileSystem.DirectoryExists(@"C:\Source").Returns(true);
        _fileSystem.DirectoryExists(@"C:\NewTarget").Returns(false);

        _console.Input.PushTextWithEnter(@"C:\Source");
        _console.Input.PushTextWithEnter(@"C:\NewTarget");
        _console.Input.PushTextWithEnter("y"); // Confirm create directory
        _console.Input.PushKey(ConsoleKey.DownArrow); // Select Simulation
        _console.Input.PushKey(ConsoleKey.Enter);

        // Act
        var (source, target, isDryRun) = _sut.PromptConfiguration();

        // Assert
        source.FullPath.Should().Be(@"C:\Source");
        target.FullPath.Should().Be(@"C:\NewTarget");
        isDryRun.Should().BeTrue();
        _fileSystem.Received(1).CreateDirectory(@"C:\NewTarget");
    }

    [Fact]
    public void PromptConfiguration_WhenTargetIsSubdirectoryOfSource_RejectsUntilValidTargetProvided()
    {
        // Arrange
        _fileSystem.DirectoryExists(@"C:\Source").Returns(true);
        _fileSystem.DirectoryExists(@"C:\Source\SubFolder").Returns(true);
        _fileSystem.DirectoryExists(@"C:\ValidTarget").Returns(true);

        _console.Input.PushTextWithEnter(@"C:\Source");
        _console.Input.PushTextWithEnter(@"C:\Source\SubFolder"); // Invalid: subfolder of source
        _console.Input.PushTextWithEnter(@"C:\ValidTarget");
        _console.Input.PushKey(ConsoleKey.Enter); // Normal mode

        // Act
        var (source, target, isDryRun) = _sut.PromptConfiguration();

        // Assert
        source.FullPath.Should().Be(@"C:\Source");
        target.FullPath.Should().Be(@"C:\ValidTarget");
        isDryRun.Should().BeFalse();
        _console.Output.Should().Contain("Zielverzeichnis darf kein Unterverzeichnis der Quelle sein");
    }

    [Fact]
    public void PromptConfiguration_WhenSourceDoesNotExist_RetriesUntilExistingDirectoryEntered()
    {
        // Arrange
        _fileSystem.DirectoryExists(@"C:\MissingSource").Returns(false);
        _fileSystem.DirectoryExists(@"C:\ExistingSource").Returns(true);
        _fileSystem.DirectoryExists(@"C:\Target").Returns(true);

        _console.Input.PushTextWithEnter(@"C:\MissingSource");
        _console.Input.PushTextWithEnter(@"C:\ExistingSource");
        _console.Input.PushTextWithEnter(@"C:\Target");
        _console.Input.PushKey(ConsoleKey.Enter); // Normal mode

        // Act
        var (source, target, isDryRun) = _sut.PromptConfiguration();

        // Assert
        source.FullPath.Should().Be(@"C:\ExistingSource");
        target.FullPath.Should().Be(@"C:\Target");
        isDryRun.Should().BeFalse();
        _console.Output.Should().Contain("Quellverzeichnis existiert nicht");
    }

    [Fact]
    public void PromptConfiguration_WhenTargetIsIdenticalToSource_RetriesUntilDifferentTargetProvided()
    {
        // Arrange
        _fileSystem.DirectoryExists(@"C:\Source").Returns(true);
        _fileSystem.DirectoryExists(@"C:\DifferentTarget").Returns(true);

        _console.Input.PushTextWithEnter(@"C:\Source");
        _console.Input.PushTextWithEnter(@"C:\Source"); // Same as source
        _console.Input.PushTextWithEnter(@"C:\DifferentTarget");
        _console.Input.PushKey(ConsoleKey.Enter);

        // Act
        var (source, target, isDryRun) = _sut.PromptConfiguration();

        // Assert
        source.FullPath.Should().Be(@"C:\Source");
        target.FullPath.Should().Be(@"C:\DifferentTarget");
        _console.Output.Should().Contain("Zielverzeichnis darf nicht mit dem Quellverzeichnis identisch sein");
    }

    [Fact]
    public void PromptConfiguration_WhenTargetCreationDeclined_PromptsForDifferentTarget()
    {
        // Arrange
        _fileSystem.DirectoryExists(@"C:\Source").Returns(true);
        _fileSystem.DirectoryExists(@"C:\NonExistentTarget").Returns(false);
        _fileSystem.DirectoryExists(@"C:\ExistingTarget").Returns(true);

        _console.Input.PushTextWithEnter(@"C:\Source");
        _console.Input.PushTextWithEnter(@"C:\NonExistentTarget");
        _console.Input.PushTextWithEnter("n"); // Decline create
        _console.Input.PushTextWithEnter(@"C:\ExistingTarget");
        _console.Input.PushKey(ConsoleKey.Enter);

        // Act
        var (source, target, isDryRun) = _sut.PromptConfiguration();

        // Assert
        source.FullPath.Should().Be(@"C:\Source");
        target.FullPath.Should().Be(@"C:\ExistingTarget");
        _fileSystem.DidNotReceive().CreateDirectory(@"C:\NonExistentTarget");
        _console.Output.Should().Contain("Bitte gib ein anderes Zielverzeichnis an");
    }

    [Fact]
    public void PromptConfiguration_WhenDefaultDirectoriesExistAndUserPressesEnter_UsesSuggestedDirectories()
    {
        var savedSource = new DirectoryRoot(@"C:\SavedSource");
        var savedTarget = new DirectoryRoot(@"D:\SavedTarget");
        var defaults = new AppSettings(savedSource, savedTarget);
        _fileSystem.DirectoryExists(savedSource.FullPath).Returns(true);
        _fileSystem.DirectoryExists(savedTarget.FullPath).Returns(true);

        _console.Input.PushTextWithEnter(string.Empty);
        _console.Input.PushTextWithEnter(string.Empty);
        _console.Input.PushKey(ConsoleKey.Enter);

        var (source, target, isDryRun) = _sut.PromptConfiguration(defaults);

        source.Should().Be(savedSource);
        target.Should().Be(savedTarget);
        isDryRun.Should().BeFalse();
        _console.Output.Should().Contain(savedSource.FullPath);
        _console.Output.Should().Contain(savedTarget.FullPath);
    }

    [Fact]
    public void PromptConfiguration_WhenUserEntersCustomPathsWithDefaultsPresent_OverridesSuggestedDirectories()
    {
        var defaults = new AppSettings(new DirectoryRoot(@"C:\SavedSource"), new DirectoryRoot(@"D:\SavedTarget"));
        _fileSystem.DirectoryExists(@"C:\SavedSource").Returns(true);
        _fileSystem.DirectoryExists(@"D:\SavedTarget").Returns(true);
        _fileSystem.DirectoryExists(@"E:\NewSource").Returns(true);
        _fileSystem.DirectoryExists(@"F:\NewTarget").Returns(true);

        _console.Input.PushTextWithEnter("\"E:\\NewSource\"");
        _console.Input.PushTextWithEnter("\"F:\\NewTarget\"");
        _console.Input.PushKey(ConsoleKey.Enter);

        var (source, target, isDryRun) = _sut.PromptConfiguration(defaults);

        source.FullPath.Should().Be(@"E:\NewSource");
        target.FullPath.Should().Be(@"F:\NewTarget");
        isDryRun.Should().BeFalse();
    }

    [Fact]
    public void PromptConfiguration_WhenDefaultDirectoriesDoNotExist_OmitsDefaultsAndRequiresManualInput()
    {
        var defaults = new AppSettings(new DirectoryRoot(@"Z:\OfflineSource"), new DirectoryRoot(@"Y:\OfflineTarget"));
        _fileSystem.DirectoryExists(@"Z:\OfflineSource").Returns(false);
        _fileSystem.DirectoryExists(@"Y:\OfflineTarget").Returns(false);
        _fileSystem.DirectoryExists(@"C:\RealSource").Returns(true);
        _fileSystem.DirectoryExists(@"C:\RealTarget").Returns(true);

        _console.Input.PushTextWithEnter(@"C:\RealSource");
        _console.Input.PushTextWithEnter(@"C:\RealTarget");
        _console.Input.PushKey(ConsoleKey.Enter);

        var (source, target, _) = _sut.PromptConfiguration(defaults);

        source.FullPath.Should().Be(@"C:\RealSource");
        target.FullPath.Should().Be(@"C:\RealTarget");
        _console.Output.Should().NotContain(@"Z:\OfflineSource");
        _console.Output.Should().NotContain(@"Y:\OfflineTarget");
    }

    [Theory]
    [InlineData(@"C:\NewSource", @"C:\NewSource")]
    [InlineData(@"C:\NewSource", @"C:\NewSource\Archive")]
    public void PromptConfiguration_WhenSavedTargetConflictsWithChosenSource_DoesNotSuggestSavedTarget(
        string chosenSourcePath,
        string savedTargetPath)
    {
        var defaults = new AppSettings(new DirectoryRoot(@"C:\OldSource"), new DirectoryRoot(savedTargetPath));
        _fileSystem.DirectoryExists(@"C:\OldSource").Returns(true);
        _fileSystem.DirectoryExists(chosenSourcePath).Returns(true);
        _fileSystem.DirectoryExists(savedTargetPath).Returns(true);
        _fileSystem.DirectoryExists(@"D:\SafeTarget").Returns(true);

        _console.Input.PushTextWithEnter(chosenSourcePath);
        _console.Input.PushTextWithEnter(@"D:\SafeTarget");
        _console.Input.PushKey(ConsoleKey.Enter);

        var (source, target, _) = _sut.PromptConfiguration(defaults);

        source.FullPath.Should().Be(chosenSourcePath);
        target.FullPath.Should().Be(@"D:\SafeTarget");
        _console.Output.Should().NotContain($"({savedTargetPath})");
    }

    [Fact]
    public void PromptConfiguration_WhenDefaultPathsContainMarkupBrackets_RendersSafelyAndAcceptsEnter()
    {
        var savedSource = new DirectoryRoot(@"C:\Fotos [2025]");
        var savedTarget = new DirectoryRoot(@"D:\Archiv [Backup]");
        var defaults = new AppSettings(savedSource, savedTarget);
        _fileSystem.DirectoryExists(savedSource.FullPath).Returns(true);
        _fileSystem.DirectoryExists(savedTarget.FullPath).Returns(true);

        _console.Input.PushTextWithEnter(string.Empty);
        _console.Input.PushTextWithEnter(string.Empty);
        _console.Input.PushKey(ConsoleKey.Enter);

        var (source, target, _) = _sut.PromptConfiguration(defaults);

        source.Should().Be(savedSource);
        target.Should().Be(savedTarget);
        _console.Output.Should().Contain(savedSource.FullPath);
        _console.Output.Should().Contain(savedTarget.FullPath);
    }

    [Fact]
    public void PromptConfiguration_WhenDirectoryExistsThrowsForDefaultPath_FallsBackToManualInput()
    {
        var defaults = new AppSettings(new DirectoryRoot(@"Z:\BrokenShare"), new DirectoryRoot(@"Y:\BrokenTarget"));
        _fileSystem.DirectoryExists(@"Z:\BrokenShare").Returns(_ => throw new IOException("network unavailable"));
        _fileSystem.DirectoryExists(@"Y:\BrokenTarget").Returns(_ => throw new IOException("network unavailable"));
        _fileSystem.DirectoryExists(@"C:\LocalSource").Returns(true);
        _fileSystem.DirectoryExists(@"C:\LocalTarget").Returns(true);

        _console.Input.PushTextWithEnter(@"C:\LocalSource");
        _console.Input.PushTextWithEnter(@"C:\LocalTarget");
        _console.Input.PushKey(ConsoleKey.Enter);

        var (source, target, _) = _sut.PromptConfiguration(defaults);

        source.FullPath.Should().Be(@"C:\LocalSource");
        target.FullPath.Should().Be(@"C:\LocalTarget");
        _console.Output.Should().NotContain(@"Z:\BrokenShare");
        _console.Output.Should().NotContain(@"Y:\BrokenTarget");
    }

    #endregion

    #region Guard Clause Tests

    [Fact]
    public void ConfirmMerge_WhenSourceOrTargetNull_ThrowsArgumentNullException()
    {
        // Arrange
        var valid = new DirectoryRoot(@"C:\Valid");

        // Act
        var actSource = () => _sut.ConfirmMerge(null!, valid, false);
        var actTarget = () => _sut.ConfirmMerge(valid, null!, false);

        // Assert
        actSource.Should().Throw<ArgumentNullException>();
        actTarget.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void RunWithProgress_WhenWorkNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.RunWithProgress(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void PromptForConflictResolution_WhenArgumentsNull_ThrowsArgumentNullException()
    {
        // Arrange
        var conflict = new FileConflict(
            new RelativeFilePath("test.txt"),
            new FileMetadata(@"C:\A\test.txt", 10, DateTime.UtcNow, DateTime.UtcNow),
            new FileMetadata(@"C:\B\test.txt", 20, DateTime.UtcNow, DateTime.UtcNow));

        // Act
        var actConflict = () => _sut.PromptForConflictResolution(null!, 1, 1, Array.Empty<IConflictResolutionStrategy>());
        var actStrategies = () => _sut.PromptForConflictResolution(conflict, 1, 1, null!);

        // Assert
        actConflict.Should().Throw<ArgumentNullException>();
        actStrategies.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void DisplayMergeSummary_WhenSummaryNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.DisplayMergeSummary(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    #endregion
}
